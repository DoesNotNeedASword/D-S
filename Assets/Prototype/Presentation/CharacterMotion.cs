using ModularCharacters;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace DungeonsNShops
{
    // The clips sample the authoritative pose. No animation event can execute a command.
    internal sealed class CharacterMotion : MonoBehaviour
    {
        private EmberEffects fire;
        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimationClipPlayable idle, walk, attack;
        private Vector3 previous;
        private bool placed;
        private float stride, gait, cycle, idleTime, attackWeight;
        private float contact = .70f;
        private SkinnedMeshRenderer animal;
        public CharacterWardrobe Wardrobe { get; private set; }

        public static CharacterMotion Spawn(Transform root, string family, string outfit, float scale, float stride)
        {
            var prefab = Resources.Load<GameObject>(family + "/Prefabs/" + outfit);
            var model = Instantiate(prefab, root, false);
            model.name = family + " " + outfit;
            model.transform.localPosition = Vector3.down;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one * scale;
            var motion = model.AddComponent<CharacterMotion>();
            motion.Wardrobe = model.GetComponent<CharacterWardrobe>();
            if (family == "Wolf")
            {
                motion.contact = .47f;
                motion.animal = model.GetComponentInChildren<SkinnedMeshRenderer>();
            }
            motion.stride = stride;
            motion.Bind(family);
            if (family == "Ember") motion.fire = new EmberEffects(model.transform);
            return motion;
        }

        private void Bind(string family)
        {
            var animator = GetComponent<Animator>();
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create(name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, family, animator);
            mixer = AnimationMixerPlayable.Create(graph, 3);
            output.SetSourcePlayable(mixer);
            idle = Connect(family + "/Idle", 0);
            walk = Connect(family + "/Stride", 1);
            if (family != "Human") attack = Connect(family + "/Attack", 2);
            graph.Play();
        }

        private AnimationClipPlayable Connect(string path, int input)
        {
            var clip = Resources.Load<AnimationClip>(path);
            if (!clip) throw new System.InvalidOperationException("Missing action " + path);
            var playable = AnimationClipPlayable.Create(graph, clip);
            playable.SetSpeed(0);
            graph.Connect(playable, 0, mixer, input);
            return playable;
        }

        public void Sample(Vector3 position, bool moving, float windup, float swing, float dt)
        {
            float distance = placed ? Map.Distance(previous, position) : 0;
            if (distance > 1.8f) distance = 0;
            previous = position;
            placed = true;
            cycle = Mathf.Repeat(cycle + distance / (stride * transform.lossyScale.y), 1);
            idleTime = Mathf.Repeat(idleTime + dt, idle.GetAnimationClip().length);
            gait = Mathf.MoveTowards(gait, moving || distance > .001f ? 1 : 0, 9 * dt);
            float action = swing > 0 ? Mathf.Lerp(1, contact, swing / 0.36f) : contact * windup;
            bool acting = windup > 0 || swing > 0;
            attackWeight = Mathf.MoveTowards(attackWeight, acting ? 1 : 0, 10 * dt);
            if (acting) attack.SetTime(action * attack.GetAnimationClip().length);
            walk.SetTime(cycle * walk.GetAnimationClip().length);
            idle.SetTime(idleTime);
            mixer.SetInputWeight(0, (1 - gait) * (1 - attackWeight));
            mixer.SetInputWeight(1, gait * (1 - attackWeight));
            mixer.SetInputWeight(2, attackWeight);
            graph.Evaluate(0);
            fire?.Sample(windup, swing);
        }

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private MaterialPropertyBlock tint;
        private Color last = Color.white;

        public void Signal(float windup, bool stunned)
        {
            if (fire != null) return;
            Color color = stunned ? new Color(.52f, 1, 1.35f) :
                Color.Lerp(Color.white, new Color(1.7f, 1.2f, .72f), windup);
            if (color == last) return;
            last = color;
            tint ??= new MaterialPropertyBlock();
            tint.SetColor(BaseColor, color);
            if (!Wardrobe)
            {
                if (animal) animal.SetPropertyBlock(color == Color.white ? null : tint);
                return;
            }
            foreach (var part in Wardrobe.parts)
                if (part.enabled) part.SetPropertyBlock(color == Color.white ? null : tint);
        }

        private void OnDisable()
        {
            placed = false;
            gait = cycle = attackWeight = 0;
        }

        private void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
