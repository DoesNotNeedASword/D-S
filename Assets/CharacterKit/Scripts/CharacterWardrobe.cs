using System;
using System.Collections.Generic;
using UnityEngine;

namespace ModularCharacters
{
    [Serializable] public class ItemRow
    {
        public int id, choice, triangles;
        public string name, slot, label;
        public string[] hide;
    }
    [Serializable] public class LookRow { public string name; public int[] items; }
    [Serializable] public class ShapeRow { public string mesh, key, slot; }
    [Serializable] public class FamilyData
    {
        public string family, master, control, rig;
        public int frames;
        public string[] slots, skin, materials;
        public string[] @base;
        public ItemRow[] items;
        public LookRow[] presets;
        public ShapeRow[] forms;
    }

    // A single armature already binds all parts from the same FBX.
    public sealed class CharacterWardrobe : MonoBehaviour
    {
        public FamilyData profile;
        public SkinnedMeshRenderer[] parts;
        public int[] startingItems = Array.Empty<int>();
        readonly Dictionary<int, ItemRow> catalog = new Dictionary<int, ItemRow>();
        readonly Dictionary<string, SkinnedMeshRenderer> meshes = new Dictionary<string, SkinnedMeshRenderer>();
        readonly Dictionary<string, int> active = new Dictionary<string, int>();
        readonly Dictionary<string, int> pending = new Dictionary<string, int>();
        int[] morphs;
        public string Family => profile.family;
        public int Current(string slot) => active.TryGetValue(slot,out var id) ? id : 0;
        public string Label(string slot) => Current(slot)==0 ? "—" : catalog[Current(slot)].label;
        public SkinnedMeshRenderer Part(string key) => meshes[key];
        void Awake() => Apply(startingItems);
        void Prepare()
        {
            if(morphs!=null) return;
            meshes.Clear();catalog.Clear();
            foreach(var p in parts) meshes.Add(p.name,p);
            foreach(var row in profile.items)
            {
                if(row.id<=0 || Array.IndexOf(profile.slots,row.slot)<0 || !meshes.ContainsKey(row.name))
                    throw new InvalidOperationException(Family+" invalid item "+row.name);
                foreach(var hidden in row.hide)
                    if(Array.IndexOf(profile.@base,hidden)<0) throw new InvalidOperationException("Unknown mask "+hidden);
                catalog.Add(row.id,row);
            }
            var indices=new int[profile.forms.Length];
            for(int i=0;i<indices.Length;i++)
            {
                var form=profile.forms[i];var mesh=meshes[form.mesh].sharedMesh;
                int index=0;
                while(index<mesh.blendShapeCount && !mesh.GetBlendShapeName(index).EndsWith(form.key,StringComparison.Ordinal))index++;
                if(index==mesh.blendShapeCount)throw new InvalidOperationException(form.key);
                indices[i]=index;
            }
            morphs=indices;
        }
        public void Apply(params int[] ids)
        {
            Prepare();pending.Clear();
            if(ids==null)throw new ArgumentNullException(nameof(ids));
            foreach(int id in ids)
            {
                if(!catalog.TryGetValue(id,out var row))throw new ArgumentException(Family+" unknown item "+id);
                if(pending.ContainsKey(row.slot))throw new ArgumentException("Repeated slot "+row.slot);
                pending.Add(row.slot,id);
            }
            active.Clear();
            foreach(var pair in pending)active.Add(pair.Key,pair.Value);
            Refresh();
        }
        public void Equip(int id)
        {
            Prepare();
            if(!catalog.TryGetValue(id,out var row))throw new ArgumentException(Family+" unknown item "+id);
            active[row.slot]=id;Refresh();
        }
        public void Clear(string slot)
        {
            Prepare();
            if(Array.IndexOf(profile.slots,slot)<0)throw new ArgumentException("Unknown slot "+slot);
            active.Remove(slot);Refresh();
        }
        public void UsePreset(string key)
        {
            foreach(var preset in profile.presets)if(preset.name==key){Apply(preset.items);return;}
            throw new ArgumentException(Family+" unknown preset "+key);
        }
        public void Cycle(string slot)
        {
            var next=Current(slot)==0;
            foreach(var it in profile.items)
            {
                if(it.slot!=slot)continue;
                if(next){Equip(it.id);return;}
                next=it.id==Current(slot);
            }
            Clear(slot);
        }
        void Refresh()
        {
            foreach(var key in profile.@base)meshes[key].enabled=true;
            foreach(var it in profile.items)
            {
                bool on=Current(it.slot)==it.id;
                meshes[it.name].enabled=on;
                if(on)foreach(var h in it.hide)meshes[h].enabled=false;
            }
            for(int i=0;i<profile.forms.Length;i++)
            {
                var f=profile.forms[i];
                meshes[f.mesh].SetBlendShapeWeight(morphs[i],Current(f.slot)!=0 ? 100f : 0f);
            }
        }
    }
}
