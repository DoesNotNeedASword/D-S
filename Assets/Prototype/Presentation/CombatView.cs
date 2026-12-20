using System.Collections.Generic;
using UnityEngine;

namespace DungeonsNShops
{
    internal sealed partial class Blockout
    {
        private readonly Dictionary<int, Transform> combatArt = new();
        private readonly HashSet<int> seen = new();
        private readonly List<int> expired = new();
        private Material floorPaint;

        private void ClearCombatArt()
        {
            combatArt.Clear();
            if (floorPaint) Object.Destroy(floorPaint);
        }

        private void RenderCombat(RaidState raidState)
        {
            seen.Clear();
            foreach (var shot in raidState.projectiles)
            {
                seen.Add(shot.id);
                if (!combatArt.TryGetValue(shot.id, out var art))
                {
                    art = combatArt[shot.id] = Group(shot.kind.ToString(), dungeon);
                    art.position = shot.position;
                    if (shot.kind == Missile.Arrow) models.Prop(art, "Arrow");
                    else if (shot.kind == Missile.Grenade)
                        models.Prop(art, shot.payload.ToString()).localScale = Vector3.one * .26f;
                    else
                    {
                        var flame = new Color(2.4f, .42f, .025f);
                        models.Part(art, "Flame", Vector3.zero, Vector3.one * .29f, flame, PrimitiveType.Sphere);
                        Glow(art, flame);
                        Spray(art, flame, .12f, .25f, .35f, 60, .15f);
                    }
                }
                art.SetPositionAndRotation(shot.position, shot.kind == Missile.Arrow
                    ? Quaternion.FromToRotation(Vector3.up, shot.velocity.normalized)
                    : Quaternion.Euler(shot.left * 440, 0, 0));
            }

            foreach (var zone in raidState.hazards)
            {
                seen.Add(zone.id);
                if (!combatArt.TryGetValue(zone.id, out var art)) combatArt[zone.id] = CreateZone(zone);
            }
            expired.Clear();
            foreach (var entry in combatArt)
                if (!seen.Contains(entry.Key)) expired.Add(entry.Key);
            foreach (int id in expired)
            {
                Object.Destroy(combatArt[id].gameObject);
                combatArt.Remove(id);
            }
        }

        private static void Glow(Transform parent, Color color)
        {
            var light = parent.gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = 3.8f;
            light.intensity = 2;
            light.shadows = LightShadows.None;
        }

        private Transform CreateZone(Hazard zone)
        {
            Transform root = Group(zone.payload.ToString(), dungeon);
            root.position = zone.center + Vector3.up * .025f;
            Color color = zone.payload switch
            {
                Item.GasBomb => new Color(.44f, .93f, .08f, .66f),
                Item.FireBomb => new Color(1.75f, .29f, .02f),
                Item.FrostBomb => new Color(.16f, .73f, 1.2f),
                _ => new Color(2f, .85f, .23f)
            };
            if (zone.payload == Item.ShardBomb)
            {
                Spray(root, color, .1f, .14f, .34f, 0, 8).Emit(90);
                return root;
            }
            var disk = models.Part(root, "Area", Vector3.zero, Vector3.one * (2 * Hazard.Radius), color, PrimitiveType.Quad);
            disk.transform.localRotation = Quaternion.Euler(90, 0, 0);
            if (!floorPaint) floorPaint = new Material(Resources.Load<Shader>("Hazard"));
            var surface = disk.GetComponent<Renderer>();
            surface.sharedMaterial = floorPaint;
            surface.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_Tint", color);
            surface.SetPropertyBlock(tint);
            if (zone.payload == Item.GasBomb)
                Spray(root, color, 2.35f, 1.45f, 2.1f, 39, .59f);
            if (zone.payload == Item.FireBomb)
            {
                Glow(root, color);
                Spray(root, color, 2.45f, .55f, .81f, 164, 1.31f);
                Spray(root, new Color(2, .82f, .12f), 2.5f, .095f, 1.1f, 72, 1.8f);
            }
            if (zone.payload == Item.FrostBomb) Spray(root, color, 2.65f, .08f, .74f, 55, .36f);
            return root;
        }

        private static ParticleSystem Spray(Transform follow, Color color, float radius, float size,
            float life, float rate, float speed)
        {
            var emitter = Group("Particles", follow);
            emitter.rotation = Quaternion.Euler(-90, 0, 0);
            var particles = emitter.gameObject.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * .7f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * .6f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * .55f, size);
            main.startColor = color;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 190;
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = rate > 0 ? 8 : 87;
            shape.radius = radius;
            var emission = particles.emission;
            emission.rateOverTime = rate;
            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            var alpha = new Gradient();
            alpha.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(.8f, 0), new GradientAlphaKey(0, 1) });
            fade.color = alpha;
            particles.GetComponent<ParticleSystemRenderer>().sharedMaterial = Resources.Load<Material>("Ember/Art/Embers");
            particles.Play();
            return particles;
        }
    }
}
