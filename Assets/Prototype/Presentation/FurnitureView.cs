using System.Collections.Generic;
using UnityEngine;

namespace DungeonsNShops
{
    internal sealed partial class Blockout
    {
        private readonly Dictionary<int, (Transform root, TextMesh title, Site kind)> placed = new();
        public bool CanPlace { get; private set; }
        private Transform preview;
        private readonly Dictionary<int, Transform> reservations = new();
        private Material previewPaint;
        private int previewId;
        private RouteProbe probe = new();

        private bool LabelVisible(WorldState world, TextMesh label, float hideWithin)
        {
            Vector3 origin = camera.transform.position;
            Vector3 target = label.transform.position;
            if (Map.Distance(origin, target) <= hideWithin) return false;
            var ray = new Ray(origin, target - origin);
            float distance = Vector3.Distance(origin, target);
            foreach (var f in world.furniture)
                if (f.Bounds.IntersectRay(ray, out float depth) && depth < distance && !world.Moving(f.id))
                    return false;
            return true;
        }

        private void RenderFurniture(WorldState world, PlayerState player, Vector2 aim)
        {
            foreach (var service in ShopLayout.Services)
                if (labels.TryGetValue(service, out var serviceLabel))
                    serviceLabel.gameObject.SetActive(LabelVisible(world, serviceLabel, 2.3f));
            foreach (var reservation in reservations.Values) reservation.gameObject.SetActive(false);
            foreach (var entry in placed)
                if (entry.Key > world.furniture.Count) entry.Value.root.gameObject.SetActive(false);
            foreach (var f in world.furniture)
            {
                if (!placed.TryGetValue(f.id, out var view) || view.kind != f.kind)
                {
                    if (view.root) Object.Destroy(view.root.gameObject);
                    var root = BuildPiece(f, false);
                    var title = f.kind == Site.Sign ? null :
                        Label(root, f.kind + " label", Vector3.up * (f.Size.y + .42f), .029f);
                    placed[f.id] = view = (root, title, f.kind);
                    displayedPhase = (DayPhase)(-1);
                }
                if (f.kind == Site.Decor) decorations[f.id].SetActive(f.rack == 0 ? world.decorated : f.decorated);
                bool moving = world.Moving(f.id);
                view.root.gameObject.SetActive(!moving);
                if (moving) ShowReservation(f);
                view.root.SetPositionAndRotation(f.position, f.Rotation);
                if (view.title)
                {
                    view.title.gameObject.SetActive(player.movingFurniture == 0 && LabelVisible(world, view.title, 3.15f));
                    view.title.text = language.Text("site." + f.kind);
                    view.title.transform.rotation = Quaternion.Euler(0, aim.x, 0);
                }
            }

            if (player.movingFurniture == 0)
            {
                if (preview) preview.gameObject.SetActive(false);
                previewId = 0;
                return;
            }
            var candidate = ShopLayout.Preview(world, player, aim.x, aim.y);
            if (candidate == null) return;
            if (candidate.id != previewId)
            {
                if (preview) Object.Destroy(preview.gameObject);
                previewId = candidate.id;
                probe = new RouteProbe();
                preview = BuildPiece(candidate, true);
                preview.name = "Furniture preview";
                previewPaint ??= new Material(Resources.Load<Shader>("Placement"));
                foreach (var renderer in preview.GetComponentsInChildren<MeshRenderer>())
                {
                    renderer.SetPropertyBlock(null);
                    var surfaces = renderer.sharedMaterials;
                    for (int i = 0; i < surfaces.Length; i++) surfaces[i] = previewPaint;
                    renderer.sharedMaterials = surfaces;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                foreach (var body in preview.GetComponentsInChildren<Collider>()) body.enabled = false;
            }
            preview.SetPositionAndRotation(candidate.position, candidate.Rotation);
            CanPlace = ShopLayout.Valid(world, candidate, probe);
            previewPaint.SetColor("_Tint", CanPlace ? new Color(.11f, 1, .43f, .62f) : new Color(1, .09f, .04f, .68f));
        }

        // A gold floor outline shows where the original returns on cancel or disconnect.
        private void ShowReservation(Furnishing f)
        {
            if (!reservations.TryGetValue(f.id, out var marker))
            {
                marker = reservations[f.id] = Group("Reserved floor", shop);
                foreach (var side in new[] { -.5f, .5f })
                {
                    models.Part(marker, "Edge", new Vector3(side, .03f, 0), new Vector3(.025f, .02f, 1), Gold);
                    models.Part(marker, "Edge", new Vector3(0, .03f, side), new Vector3(1, .02f, .025f), Gold);
                }
            }
            marker.localScale = new Vector3(f.Size.x, 1, f.Size.z);
            marker.SetPositionAndRotation(f.position, f.Rotation);
            marker.gameObject.SetActive(true);
        }

        private Transform BuildPiece(Furnishing f, bool ghost)
        {
            var root = Group(f.kind.ToString(), shop);
            switch (f.kind)
            {
                case Site.Shelf:
                case Site.Bench:
                case Site.Register:
                case Site.Table:
                    models.Table(root, Vector3.zero, new Vector3(f.Size.x, .95f, f.Size.z), f.kind == Site.Bench);
                    break;
                case Site.Chest:
                    var chest = models.Prop(root, "GoblinChest");
                    var bounds = chest.GetComponentInChildren<Renderer>().bounds;
                    var scale = new Vector3(f.Size.x / bounds.size.x, f.Size.y / bounds.size.y, f.Size.z / bounds.size.z);
                    chest.localScale = Vector3.Scale(chest.localScale, scale);
                    chest.localPosition = Vector3.Scale(new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z), scale);
                    break;
                case Site.Cabinet:
                    models.Part(root, "Oak body", Vector3.up * .98f, new Vector3(1.19f, 1.77f, .58f), MedievalModels.Oak);
                    foreach (int side in new[] { -1, 1 })
                    {
                        var door = models.Prop(root, "Shelf");
                        door.localPosition = new Vector3(.295f * side, .98f, -.3f);
                        door.localRotation = Quaternion.Euler(-90, 0, 0);
                        door.localScale = new Vector3(.57f, .08f, 1.62f);
                        models.Part(root, "Handle", new Vector3(.083f * side, .98f, -.37f), new Vector3(.045f, .18f, .05f), Gold);
                    }
                    foreach (float y in new[] { .07f, 1.87f })
                        models.Shelf(root, Vector3.up * y, new Vector3(1.32f, .14f, .68f), false);
                    break;
                case Site.Bed:
                    models.Shelf(root, Vector3.up * .22f, new Vector3(1.15f, .34f, 1.76f), false);
                    models.Part(root, "Wool blanket", Vector3.up * .48f, new Vector3(1.06f, .17f, 1.55f), MedievalModels.Cloth);
                    models.Part(root, "Pillow", new Vector3(0, .61f, .55f), new Vector3(.88f, .15f, .39f), new Color(.77f,.68f,.52f));
                    break;
                case Site.Sign:
                    var board = Box(root, "Shop sign", Vector3.up * 1.42f, ShopTargets.SignSize, Threat);
                    models.Part(board.transform, "Brass crest", new Vector3(0, .54f, 0), new Vector3(.18f, .14f, 1.12f), MedievalModels.Brass, roll: 15);
                    Box(root, "Sign post", Vector3.up * .77f, new Vector3(.12f, 1.55f, .12f), Wood);
                    if (!ghost)
                    {
                        signs[f.id] = (board.GetComponent<Renderer>(),
                            Label(root, "Sign text", new Vector3(0, 1.42f, -.1f), .022f));
                    }
                    break;
                case Site.Decor:
                    models.Shelf(root, Vector3.up * .35f, new Vector3(.8f, .7f, .8f), false);
                    var herb = Box(root, "Decoration", Vector3.up * 1.1f, new Vector3(.6f, .8f, .6f), Gold);
                    herb.GetComponent<Renderer>().enabled = false;
                    models.ItemModel(herb.transform, Item.Herb);
                    if (!ghost) decorations[f.id] = herb;
                    break;
                case Site.Bin:
                    models.Bin(root, Vector3.zero);
                    break;
                case Site.Warehouse:
                    foreach (float height in new[] { .925f, 1.47f })
                        for (int i = -1; i <= 1; i++)
                            models.Shelf(root, new Vector3(0, height, i * 2.03f), new Vector3(2.04f,.065f,.65f), true);
                    foreach (float end in new[] { -3f, 3f })
                    {
                        Transform stile = models.Prop(root, "Shelf");
                        stile.localPosition = new Vector3(0, .8f, end);
                        stile.localRotation = Quaternion.Euler(90, 0, 0);
                        stile.localScale = new Vector3(.69f,.10f,1.6f);
                    }
                    break;
            }
            return root;
        }
    }
}
