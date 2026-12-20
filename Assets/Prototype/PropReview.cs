#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace DungeonsNShops
{
    // Uses the runtime mesh factory and camera, isolated from the live save and network.
    internal static class PropReview
    {
        private const string Folder = "Logs/Props/";
        private const string Art = "Assets/Prototype/Resources/Atelier/Maps";
        private const float Step = 1f / 30;
        private const int Layer = 30;
        private static readonly Vector3 Studio = new(16, 12, 3);

        public static void Capture(Blockout view, WorldState state, PlayerState p, Camera camera)
        {
            Directory.CreateDirectory(Folder);
            p.zone = Zone.Shop;
            p.position = new Vector3(-3, 0, .28f);
            foreach (Item product in new[] {Item.Tonic, Item.Focus, Item.Ward, Item.Brew, Item.Herb, Item.Ore, Item.Ember, Item.Helm, Item.Boots})
                state.shelf.stock.Add(new ShelfStock { item = (int)product, count = 1 });
            for (int i = 0; i < 24; i++)
                if (i % 4 != 3) state.warehouse.Add(new Crate { id=100+i, rackSlot=i, item=(int)Item.Herb, count=2 });
            view.Render(state,p,new Vector2(0,21),Step,true);
            camera.Render();
            Shot(camera,"Goods");
            p.position = new Vector3(-7.28f,0,-.18f);
            p.carriedCrate = new Crate { id=8, item=(int)Item.Herb, count=2 };
            view.Render(state,p,new Vector2(0,10),1,true);
            Shot(camera,"Cargo");
            p.position = new Vector3(-.43f,0,3.32f);
            p.carriedCrate = null;
            state.customer = new Customer { id=2, phase=CustomerPhase.Checkout, payment=new[] {50000,1000,8,6} };
            view.Render(state,p,new Vector2(9,22),1,true);
            Shot(camera,"Checkout");
            view.Hide();
            var models = new MedievalModels();
            var rt = camera.targetTexture;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.cullingMask=1<<Layer;
            camera.orthographic=true;
            camera.allowHDR=false;
            camera.allowMSAA=false;
            camera.backgroundColor=new Color(.16f,.155f,.18f,0);
            var names=Directory.GetFiles(Art,"*.png").Select(Path.GetFileNameWithoutExtension).OrderBy(x=>x).ToArray();
            int columns=names.Length > 16 ? 5 : 4;
            int rows=(names.Length+columns-1)/columns;
            var gallery=new Texture2D(columns*360,rows*280,TextureFormat.RGB24,false);
            var fill = Enumerable.Repeat((Color32)camera.backgroundColor,gallery.width*gallery.height).ToArray();
            gallery.SetPixels32(fill);
            long textureBytes = 0, meshBytes = 0;
            int triangles = 0;
            for(int i=0; i<names.Length; i++)
            {
                string name=names[i];
                Transform subject=new GameObject(name).transform;
                if (name=="CorkedFlask") models.ItemModel(subject,Item.Focus);
                else models.Prop(subject,name);
                if(name is "Workbench" or "Counter") subject.localScale=new Vector3(1.8f,.85f,.81f);
                var mesh=subject.GetComponentInChildren<MeshFilter>().sharedMesh;
                var map = Resources.Load<Texture2D>("Atelier/Maps/" + name);
                textureBytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(map);
                meshBytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(mesh);
                triangles += (int)mesh.GetIndexCount(0) / 3;
                Debug.Log($"PROP {name} {mesh.GetIndexCount(0)/3} tris {map.format}");
                if (name is "VisoredHelm" or "Breeches" or "FieldCoat" or "KiteShield" or "HerbalBundle" or "Boots" or "CoalHeart" or "IronOre" or "Greatblade" or "GoblinChest" or "GoblinHut" or "GoblinTent") subject.localRotation=Quaternion.Euler(0,180,0);
                Frame(camera,subject,16,-16,360,280,gallery,360*(i%columns) + (i/columns == rows-1 ? (columns*rows-names.Length)*180 : 0),280*(rows-1-i/columns));
                subject.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(subject.gameObject);
            }
            Debug.Log($"PROPS {names.Length} models {triangles} tris {meshBytes} mesh bytes {textureBytes} texture bytes");
            File.WriteAllBytes(Folder+"Gallery.jpg",gallery.EncodeToJPG(95));
            UnityEngine.Object.Destroy(gallery);
            ExportIcons(models,camera);
            camera.targetTexture=rt;
            models.Dispose();
        }

        private static void ExportIcons(MedievalModels models, Camera camera)
        {
            string destination = Folder + "Icons";
            Directory.CreateDirectory(destination);
            for (int i = 0; i < Catalog.Count; i++)
            {
                var item = (Item)i;
                var subject = new GameObject(item.ToString()).transform;
                models.ItemModel(subject, item);
                var model = subject.GetChild(0);
                model.localRotation = item switch
                {
                    Item.Bow or Item.Arrow or Item.Blade or Item.Staff or Item.Club or Item.Dagger => Quaternion.Euler(0, 0, -36),
                    Item.Greatblade => Quaternion.Euler(0, 0, 33),
                    Item.Tonic or Item.Ward or Item.Brew or Item.Focus => Quaternion.identity,
                    _ => Quaternion.Euler(0, 180, 0)
                };
                float pitch = item == Item.Trap ? 40 : Catalog.Get(i).Damage > 0 ? 2 : 9;
                float yaw = item is Item.Shield or Item.Helm ? -21 : -10;
                RenderIcon(camera, subject, pitch, yaw, 256, $"{destination}/{i}.png");
                if (Catalog.Get(i).Damage > 0)
                {
                    model.localRotation = Quaternion.Euler(0, item == Item.Greatblade ? 180 : 0, 0);
                    RenderIcon(camera, subject, pitch, yaw, 128, $"{destination}/{i}_tall.png");
                }
                subject.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(subject.gameObject);
            }
        }

        private static void RenderIcon(Camera camera, Transform subject, float pitch, float yaw, int width, string path)
        {
            var image = new Texture2D(width,256,TextureFormat.RGBA32,false);
            // URP can discard target alpha. The difference of two clear colors
            // measures the coverage of the mesh without keying out any painted tone.
            camera.backgroundColor = Color.black;
            Frame(camera,subject,pitch,yaw,width,256,image,0,0);
            var pixels = image.GetPixels32();
            camera.backgroundColor = Color.white;
            Frame(camera,subject,pitch,yaw,width,256,image,0,0);
            var white = image.GetPixels32();
            for (int k=0; k<pixels.Length; k++)
            {
                int delta = (white[k].r-pixels[k].r + white[k].g-pixels[k].g + white[k].b-pixels[k].b) / 3;
                pixels[k].a = delta > 120 ? (byte)0 : (byte)255;
            }
            image.SetPixels32(pixels);
            image.Apply();
            int solid = pixels.Count(px => px.a > 200);
            if (solid < 800 || solid > pixels.Length * .92 || pixels[0].a > 1)
                throw new InvalidDataException($"Icon alpha {path} {solid}");
            File.WriteAllBytes(path, image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
        }

        private static void Frame(Camera cam,Transform subject,float pitch,float yaw,int w,int h,Texture2D output,int x,int y)
        {
            subject.position=Studio;
            foreach (var t in subject.GetComponentsInChildren<Transform>()) t.gameObject.layer=Layer;
            cam.transform.rotation=Quaternion.Euler(pitch,yaw,0);
            Bounds bounds=new();
            bool first=true;
            foreach(var filter in subject.GetComponentsInChildren<MeshFilter>())
            {
                var vertices=UnityEditor.MeshUtility.AcquireReadOnlyMeshData(filter.sharedMesh);
                var positions=new Unity.Collections.NativeArray<Vector3>(filter.sharedMesh.vertexCount,Unity.Collections.Allocator.Temp);
                vertices[0].GetVertices(positions);
                var local=Quaternion.Inverse(cam.transform.rotation);
                foreach(var point in positions)
                {
                    var p=local*(filter.transform.TransformPoint(point)-Studio);
                    if(first) bounds=new Bounds(p,Vector3.zero);
                    else bounds.Encapsulate(p);
                    first=false;
                }
                positions.Dispose();
                vertices.Dispose();
            }
            cam.transform.position=Studio+cam.transform.rotation*bounds.center-cam.transform.forward*5;
            cam.orthographicSize=Mathf.Max(bounds.extents.y,bounds.extents.x*h/w)*1.14f;
            var target=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
            var previous=RenderTexture.active;
            cam.targetTexture=target;
            cam.aspect=(float)w/h;
            cam.Render();
            RenderTexture.active=target;
            output.ReadPixels(new Rect(0,0,w,h),x,y);
            RenderTexture.active=previous;
            cam.targetTexture=null;
            RenderTexture.ReleaseTemporary(target);
        }

        private static void Shot(Camera camera,string name)
        {
            var previous=RenderTexture.active;
            camera.Render();
            var target=camera.targetTexture;
            RenderTexture.active=target;
            var frame=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            frame.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
            File.WriteAllBytes(Folder+name+".jpg",frame.EncodeToJPG(95));
            RenderTexture.active=previous;
            UnityEngine.Object.Destroy(frame);
        }
    }
}
#endif
