using System.Collections.Generic;
using UnityEngine;

namespace DungeonsNShops
{
    internal sealed partial class MedievalModels
    {
        private readonly Dictionary<string, GameObject> imported = new();
        private readonly Dictionary<(string, Item?), Material> paintedMaterials = new();
        private Shader enamel;

        private Transform PlaceModel(Transform parent, string asset, Item? potion = null, GameObject prefab = null)
        {
            if (!prefab && !imported.TryGetValue(asset, out prefab))
                imported[asset] = prefab = Resources.Load<GameObject>("Atelier/" + asset);
            if (!prefab) throw new System.InvalidOperationException("Missing model " + asset);
            string atlas = asset == "Shelf" ? "Workbench" : asset;
            var key = (atlas, potion);
            if (!paintedMaterials.TryGetValue(key, out var paint))
            {
                var texture = Resources.Load<Texture2D>("Atelier/Maps/" + atlas);
                if (!texture) throw new System.InvalidOperationException("Missing prop atlas " + atlas);
                if (!enamel) enamel = Resources.Load<Shader>("Atelier/Enamel");
                paint = new Material(enamel) { name = asset + " " + potion };
                paint.SetTexture("_BaseMap", texture);
                paint.SetFloat("_SurfaceKind", asset switch
                {
                    "CorkedFlask" => 1, "CoalHeart" => 2, "CoinStack" => 3, "Bow" => -1, _ => 0
                });
                paint.SetColor("_BaseColor", potion switch
                {
                    Item.Tonic => new Color(.20f, .93f, .66f),
                    Item.Focus => new Color(.78f, .22f, 1),
                    Item.Ward => new Color(1, .64f, .12f),
                    Item.Brew => new Color(.10f, .72f, 1),
                    _ => Color.white
                });
                paintedMaterials.Add(key, paint);
            }
            var root = Object.Instantiate(prefab, parent, false);
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
                renderer.sharedMaterial = paint;
            return root.transform;
        }
    }
}
