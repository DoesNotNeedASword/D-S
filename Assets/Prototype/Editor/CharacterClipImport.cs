using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DungeonsNShops.Editor
{
    // CharacterKit exports Generic armatures. Only bone curves belong in shared actions.
    public static class CharacterClipImport
    {
        [MenuItem("Tools/Prototype/Import character motion")]
        public static void Import()
        {
            foreach (string folder in Directory.GetDirectories("Tools/Characters"))
            {
                string family = Path.GetFileName(folder);
                string target = "Assets/CharacterKit/Resources/" + family;
                if (!Directory.Exists(target)) continue;
                foreach (string source in Directory.GetFiles(folder, "*.fbx"))
                    ConvertClip(source, family, target);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("CHARACTER CLIPS READY");
        }

        private static void ConvertClip(string source, string family, string target)
        {
            string name = Path.GetFileNameWithoutExtension(source);
            string temp = AssetDatabase.GenerateUniqueAssetPath("Assets/CharacterTake.fbx");
            File.Copy(source, temp);
            try
            {
                AssetDatabase.ImportAsset(temp, ImportAssetOptions.ForceSynchronousImport);
                var importer = (ModelImporter)AssetImporter.GetAtPath(temp);
                importer.animationType = ModelImporterAnimationType.Generic;
                importer.animationCompression = ModelImporterAnimationCompression.Off;
                importer.importAnimation = true;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.SaveAndReimport();
                var take = AssetDatabase.LoadAllAssetsAtPath(temp).OfType<AnimationClip>().First(c => !c.name.StartsWith("__"));
                var bindings = AnimationUtility.GetCurveBindings(take);
                string path = target + "/" + name + ".anim";
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                if (!clip)
                {
                    clip = new AnimationClip { name = name };
                    AssetDatabase.CreateAsset(clip, path);
                }
                clip.ClearCurves();
                clip.frameRate = 30;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(target + "/Prefabs/Base.prefab");
                foreach (var binding in bindings)
                {
                    if (binding.type != typeof(Transform) || binding.path.Length == 0) continue;
                    bool rotation = binding.propertyName.StartsWith("m_LocalRotation");
                    if (!rotation && !(binding.propertyName.StartsWith("m_LocalPosition") && binding.path.EndsWith("Pelvis"))) continue;
                    var dest = binding;
                    if (!prefab.transform.Find(dest.path)) dest.path = family + "/" + binding.path;
                    if (!prefab.transform.Find(dest.path))
                        throw new InvalidDataException("No bone in " + family + " for " + dest.path);
                    AnimationUtility.SetEditorCurve(clip, dest, AnimationUtility.GetEditorCurve(take, binding));
                }
                clip.EnsureQuaternionContinuity();
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = name != "Attack";
                settings.startTime = 0;
                settings.stopTime = take.length;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                EditorUtility.SetDirty(clip);
                if (AnimationUtility.GetCurveBindings(clip).Length < 60) throw new InvalidDataException("Missing curves " + source);
                Debug.Log($"BAKED {family}/{name} {clip.length:F3}s {clip.frameRate}fps, source {bindings.Length} curves.");
            }
            finally
            {
                AssetDatabase.DeleteAsset(temp);
            }
        }
    }
}
