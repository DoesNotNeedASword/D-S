using System.Collections.Generic;
using UnityEngine;

namespace DungeonsNShops
{
    internal sealed partial class CharacterMotion
    {
        private readonly Dictionary<string, Transform> bones = new();
        private float running;
        private Transform bow, nocked;
        private Bowstring stringView;

        internal sealed class Bowstring
        {
            private readonly MeshRenderer mesh;
            private readonly MaterialPropertyBlock draw = new();

            public Bowstring(Transform bow) => mesh = bow.GetComponentInChildren<MeshRenderer>();

            public void Follow(Transform arrow)
            {
                var nock = arrow.TransformPoint(Vector3.down * .403f);
                var offset = mesh.transform.InverseTransformPoint(nock) + Vector3.right * .281f;
                draw.SetVector("_StringOffset", arrow.gameObject.activeSelf ? offset : Vector3.zero);
                mesh.SetPropertyBlock(draw);
            }
        }

        private void CacheBones()
        {
            foreach (var part in GetComponentsInChildren<Transform>(true)) bones[part.name] = part;
        }

        public void EquipBow(MedievalModels models)
        {
            bones["Hunter_Club"].gameObject.SetActive(false);
            bow = models.Prop(transform, "Bow");
            bow.localScale = Vector3.one * .98f;
            stringView = new Bowstring(bow);
            var quiver = models.Part(bones["Chest"], "Quiver", Vector3.zero,
                new Vector3(.17f, .245f, .17f), MedievalModels.Oak, PrimitiveType.Cylinder).transform;
            quiver.SetPositionAndRotation(bones["Chest"].position - transform.forward * .19f,
                transform.rotation * Quaternion.Euler(0, 0, -32));
            for (int i = -1; i <= 1; i++)
            {
                var arrow = models.Prop(bones["Chest"], "Arrow");
                arrow.localScale = Vector3.one * .86f;
                arrow.SetPositionAndRotation(quiver.position + quiver.up * .13f + quiver.right * (i * .046f),
                    quiver.rotation * Quaternion.Euler(0, 0, 180 - i * 7));
            }
            nocked = models.Prop(transform, "Arrow");
            nocked.localScale = Vector3.one * .76f;
        }

        // World-space corrections use the model's lateral axis, independent of the bind pose.
        private void Pitch(string joint, float angle)
        {
            if (bones.TryGetValue(joint, out var bone))
                bone.rotation = Quaternion.AngleAxis(angle, transform.right) * bone.rotation;
        }

        private void RunPose()
        {
            float phase = cycle * Mathf.PI * 2;
            float step = Mathf.Sin(phase);
            float bound = Mathf.Abs(Mathf.Cos(phase));
            float weight = running * (1 - attackWeight);
            if (animal)
            {
                // The spine flexes as the hind legs gather under the body, then extends into flight.
                Pitch("Spine", 11 * weight * step);
                Pitch("Neck", -12 * weight * step);
                Pitch("Thigh.L", 25 * weight * step);
                Pitch("Thigh.R", 25 * weight * Mathf.Sin(phase + .45f));
                Pitch("UpperArm.R", -24 * weight * step);
                Pitch("UpperArm.L", -24 * weight * Mathf.Sin(phase + .45f));
                Pitch("Tail.01", 14 * weight * step);
            }
            else
            {
                Pitch("Chest", 17 * weight);
                Pitch("Head", -13 * weight);
                Pitch("Arm.L", 24 * weight * step);
                Pitch("Arm.R", -24 * weight * step);
                Pitch("Forearm.L", -36 * weight);
                Pitch("Forearm.R", -36 * weight);
                Pitch("Thigh.L", 18 * weight * step);
                Pitch("Thigh.R", -18 * weight * step);
                Pitch("Shin.L", 31 * weight * Mathf.Max(0, step));
                Pitch("Shin.R", 31 * weight * Mathf.Max(0, -step));
            }
            transform.localPosition += Vector3.up * (.085f * weight * bound);
        }

        internal static float Fall(CombatState state)
        {
            float left = state?.Left(Status.Knockdown) ?? 0;
            float age = StatusRule.Get(Status.Knockdown).Duration - left;
            return Mathf.SmoothStep(0, 1, Mathf.Min(age / .24f, left / .43f));
        }

        public void Pose(CombatState state, float windup)
        {
            float fall = Fall(state);
            if (fall > 0)
            {
                Pitch("Thigh.R", -34 * fall);
                Pitch("Thigh.L", -22 * fall);
                Pitch("Shin.R", 48 * fall);
                Pitch("Shin.L", 30 * fall);
                Pitch("Chest", 17 * fall);
                Pitch("Head", 13 * fall);
                transform.localRotation = animal ? Quaternion.Euler(0, 0, 86 * fall) : Quaternion.Euler(-83 * fall, 0, 8 * fall);
                transform.localPosition += new Vector3(animal ? .28f : 0, animal ? .24f : .19f, animal ? 0 : .65f) * fall;
            }
            if (!bow) return;
            var left = bones["Hand.L"];
            var right = bones["Hand.R"];
            var up = transform.up;
            var side = transform.right;
            var forward = transform.forward;
            var aim = bones["Chest"].position + up * (.07f + windup * .19f) - side * .12f;
            PartnerOutfit.Bend(left, aim + forward * (.34f + .17f * windup), -side - up);
            PartnerOutfit.Bend(right, aim + side * .12f + forward * (.26f - .28f * windup), side);
            bow.SetPositionAndRotation(left.position, transform.rotation * Quaternion.Euler(0, -66, 22 - 12 * windup));
            nocked.gameObject.SetActive(windup > 0);
            nocked.SetPositionAndRotation(left.position + up * .04f + forward * (.12f - .21f * windup),
                transform.rotation * Quaternion.Euler(90, 0, 0));
            stringView.Follow(nocked);
        }
    }
}
