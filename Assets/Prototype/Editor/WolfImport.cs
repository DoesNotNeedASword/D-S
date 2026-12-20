using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DungeonsNShops.Editor
{
    // Preserve the original Generic rig and sample its three takes through CharacterMotion.
    public static class WolfImport
    {
        private const string Family = "Assets/Prototype/Resources/Wolf";
        private const string Source = Family + "/Art/Unit.fbx";
        private const string Prefab = Family + "/Prefabs/Base.prefab";

        [MenuItem("Tools/Prototype/Import wolf motion")]
        public static void Prepare()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(Source);
            if (!importer) throw new FileNotFoundException(Source);
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.optimizeGameObjects = false;
            importer.importAnimation = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.SaveAndReimport();

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            var takes = AssetDatabase.LoadAllAssetsAtPath(Source).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__", StringComparison.Ordinal))
                .ToDictionary(c => c.name.Split('|').Last(), StringComparer.OrdinalIgnoreCase);
            Bake(model, takes["Idle"], "Idle", 80);
            Bake(model, takes["Walk"], "Stride", 32);
            Bake(model, takes["Attack"], "Attack", 30);
            AssetDatabase.SaveAssets();

            // Keep only one copy of each clip in Resources.
            importer.importAnimation = false;
            importer.SaveAndReimport();
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Source));
            try
            {
                instance.name = "Base";
                if (!instance.GetComponent<Animator>()) instance.AddComponent<Animator>();
                var skin = instance.GetComponentInChildren<SkinnedMeshRenderer>();
                if (!skin || !skin.sharedMesh) throw new InvalidDataException("Missing wolf skin");
                skin.sharedMaterial = Coat();
                var bounds = skin.localBounds;
                bounds.Expand(bounds.size * .65f);
                skin.localBounds = bounds;

                // The local forward vector is +Z for every actor in the prototype.
                var bones = instance.GetComponentsInChildren<Transform>(true);
                var head = bones.Single(t => t.name == "Head");
                var pelvis = bones.Single(t => t.name == "Pelvis");
                if (head.position.z < pelvis.position.z)
                    foreach (Transform branch in instance.transform)
                        branch.RotateAround(instance.transform.position, Vector3.up, 180);
                if (head.position.z - pelvis.position.z < .4f || pelvis.position.y is < .4f or > .9f)
                    throw new InvalidDataException($"Wolf axis/scale mismatch {head.position} {pelvis.position}");

                if (!AssetDatabase.IsValidFolder(Family + "/Prefabs"))
                    AssetDatabase.CreateFolder(Family, "Prefabs");
                if (!PrefabUtility.SaveAsPrefabAsset(instance, Prefab))
                    throw new IOException("Could not save " + Prefab);
                AssetDatabase.SaveAssets();
                Debug.Log($"WOLF READY {skin.sharedMesh.GetIndexCount(0)/3} tris, {skin.bones.Length} bones, head {head.position}");
            }
            finally { Object.DestroyImmediate(instance); }
        }

        private static Material Coat()
        {
            const string path = Family + "/Art/Coat.mat";
            var coat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(Family + "/Art/Texture_0.png");
            if (!atlas) throw new InvalidDataException("Missing wolf atlas");
            if (!coat)
            {
                coat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(coat, path);
            }
            coat.SetTexture("_BaseMap", atlas);
            coat.SetFloat("_Smoothness", .08f);
            EditorUtility.SetDirty(coat);
            return coat;
        }

        private static void Bake(GameObject model, AnimationClip take, string name, int frames)
        {
            var bindings = new List<EditorCurveBinding>();
            var curves = new List<AnimationCurve>();
            foreach (var binding in AnimationUtility.GetCurveBindings(take))
            {
                if (binding.type != typeof(Transform) || binding.path.Length == 0) continue;
                Transform bone = model.transform.Find(binding.path);
                if (!bone) throw new InvalidDataException(name + " cannot bind " + binding.path);
                if (bone.parent == model.transform) continue;
                bool translation = bone.name == "Pelvis" && binding.propertyName.StartsWith("m_LocalPosition");
                if (!translation && !binding.propertyName.StartsWith("m_LocalRotation")) continue;
                bindings.Add(binding);
                curves.Add(AnimationUtility.GetEditorCurve(take, binding));
            }
            if (bindings.Count < 60 || Mathf.Abs(take.length - frames / 30f) > .04f)
                throw new InvalidDataException($"Incomplete wolf take {name} ({bindings.Count} curves, {take.length}s)");

            string path = Family + "/" + name + ".anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (!clip)
            {
                clip = new AnimationClip { name = name };
                AssetDatabase.CreateAsset(clip, path);
            }
            clip.ClearCurves();
            clip.frameRate = 30;
            AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());
            clip.EnsureQuaternionContinuity();
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.startTime = 0;
            settings.stopTime = take.length;
            settings.loopTime = name != "Attack";
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            Debug.Log($"WOLF {name} {clip.length:F3}s, {bindings.Count} curves");
        }
    }
}
