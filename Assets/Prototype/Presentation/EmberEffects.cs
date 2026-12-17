using UnityEngine;

namespace DungeonsNShops
{
    internal sealed class EmberEffects
    {
        private static readonly int Heat = Shader.PropertyToID("_Heat");
        private readonly MaterialPropertyBlock properties = new();
        private readonly SkinnedMeshRenderer surface;
        private readonly ParticleSystem burst;
        private readonly Light glow;
        private bool releasing;

        public EmberEffects(Transform model)
        {
            surface = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
            Transform Find(string name) => System.Array.Find(surface.bones, bone => bone.name == name);
            Transform core = Find("Heart");
            var material = Resources.Load<Material>("Ember/Art/Embers");
            var gold = new Color(1, .61f, .07f, .95f);
            var flame = new Color(1, .19f, .012f, .76f);
            var ash = new Color(.12f, .08f, .11f, .34f);

            ParticleSystem Make(Transform follow, string label, Color color, float rate, int cap,
                float lifetime, float speed, float size, float spread, float height, bool blast = false)
            {
                var obj = new GameObject(label);
                obj.transform.SetParent(follow, false);
                obj.transform.position = follow.position + model.up * height;
                obj.transform.rotation = Quaternion.LookRotation(blast ? model.forward : model.up);
                var ps = obj.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.maxParticles = cap;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.scalingMode = ParticleSystemScalingMode.Shape;
                main.startLifetime = new ParticleSystem.MinMaxCurve(.56f * lifetime, lifetime);
                main.startSpeed = new ParticleSystem.MinMaxCurve(.65f * speed, speed);
                main.startColor = color;
                main.startSize = new ParticleSystem.MinMaxCurve(.48f * size, size);
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = blast ? 31 : 21;
                shape.radius = spread;
                var emission = ps.emission;
                emission.rateOverTime = rate;
                var fade = ps.colorOverLifetime;
                fade.enabled = true;
                var envelope = new Gradient();
                envelope.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(
                    color == ash ? Color.white : new Color(1, .22f, .02f), 1) },
                    new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .16f), new GradientAlphaKey(0, 1) });
                fade.color = envelope;
                var renderer = ps.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                ps.Play();
                return ps;
            }

            var crown = Find("Crown");
            Make(crown, "Smoke", ash, 8, 12, 1.35f, .85f, .71f, .18f, .32f);
            Make(crown, "Flames", flame, 30, 18, .52f, 1.46f, .38f, .16f, .23f);
            Make(Find("Whorl"), "Cinders", gold, 38, 48, 1.26f, 2.2f, .079f, .69f, -.44f);
            burst = Make(core, "Release", gold, 0, 48, .54f, 7.3f, .29f, .14f, 0, true);
            var lantern = new GameObject("Radiance");
            lantern.transform.SetParent(core, false);
            lantern.transform.position = core.position + model.forward * .48f;
            glow = lantern.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.range = 4.7f;
            glow.color = new Color(1f, .27f, .035f);
            glow.shadows = LightShadows.None;
        }

        public void Sample(float windup, float swing)
        {
            if (swing > 0 && !releasing) burst.Emit(46);
            releasing = swing > 0;
            float heat = releasing ? Mathf.Clamp01(swing / .36f) : windup * windup;
            properties.SetFloat(Heat, heat);
            surface.SetPropertyBlock(properties);
            glow.intensity = 2.8f + heat * 10 + .6f * Mathf.Sin(Time.time * 8);
        }
    }
}
