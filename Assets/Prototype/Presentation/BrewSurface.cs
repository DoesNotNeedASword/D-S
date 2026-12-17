using UnityEngine;

namespace DungeonsNShops
{
    // Visual feedback only. Timing, ingredient selection and effects belong to GameWorld.
    internal sealed class BrewSurface
    {
        private readonly Mesh disk;
        private readonly Material brew;
        private static readonly int Tint = Shader.PropertyToID("_LiquidColor");
        private static readonly int Flow = Shader.PropertyToID("_Flow");

        public BrewSurface(Transform pot)
        {
            var surface = new GameObject("Brew surface",typeof(MeshFilter),typeof(MeshRenderer));
            surface.transform.SetParent(pot,false);
            surface.transform.localPosition = Vector3.up * .095f;
            const int sides = 48;
            Vector3[] ring = new Vector3[sides + 1];
            int[] triangles = new int[sides * 3];
            for (int i = 0; i < sides; i++)
            {
                float angle = i * Mathf.PI * 2 / sides;
                ring[i+1] = new Vector3(.346f * Mathf.Cos(angle),0,.327f * Mathf.Sin(angle));
                triangles[i*3+1] = (i+1)%sides + 1;
                triangles[i*3+2] = i+1;
            }
            disk = new Mesh { name = "Brew", vertices = ring, triangles = triangles };
            surface.GetComponent<MeshFilter>().sharedMesh = disk;
            brew = new Material(Resources.Load<Shader>("Atelier/Distillate"));
            var renderer = surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = brew;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public void Show(StationSession session, Vector3 spoon)
        {
            Color color = new Color(.13f,.47f,.46f);
            int count = 0;
            foreach (var piece in session.pieces)
            {
                if (piece.stage != ReagentStage.Pot) continue;
                Color pigment = (Item)piece.item switch
                {
                    Item.Herb => piece.ground ? new Color(.95f,.21f,.36f) : new Color(.40f,.92f,.27f),
                    Item.Ore => piece.ground ? new Color(.24f,.65f,1) : new Color(.64f,.20f,.92f),
                    _ => new Color(1,.44f,.04f)
                };
                color = Color.Lerp(color, pigment, 1f / ++count);
            }
            brew.SetColor(Tint,color);
            brew.SetVector(Flow,new Vector4(spoon.x,spoon.z,session.step == CraftStep.Stir ? 1 : 0,session.stir));
        }

        public void Dispose()
        {
            Object.Destroy(disk);
            Object.Destroy(brew);
        }
    }
}
