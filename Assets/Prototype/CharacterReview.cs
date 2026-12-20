#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DungeonsNShops
{
    // A disposable world drives the actual scene, presenter, camera and damage code.
    internal sealed partial class CharacterReview : MonoBehaviour
    {
        private const string Key = "DungeonsNShops.CharacterReview";
        private const float Step = 1f / 30;
        private const string Folder = "Logs/Characters/";
        private GameWorld world;
        private PlayerState player;
        private Blockout view;
        private Camera cam;
        private Texture2D frame;
        private RenderTexture target;
        private int tick, hits;
        private string mode;

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Prototype.unity");
            SessionState.SetString(Key, Environment.GetEnvironmentVariable("CHARACTER_REVIEW") ?? "Pilot");
            EditorApplication.isPlaying = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartReview()
        {
            string mode = SessionState.GetString(Key, "");
            if (mode.Length == 0) return;
            SessionState.EraseString(Key);
            new GameObject("Character review").AddComponent<CharacterReview>().mode = mode;
        }

        private void Setup()
        {
            Directory.CreateDirectory(Folder);
            PrototypeGame game = FindAnyObjectByType<PrototypeGame>();
            game.enabled = false;
            view = (Blockout)typeof(PrototypeGame).GetField("view", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            foreach (Canvas canvas in FindObjectsByType<Canvas>())
                canvas.enabled = false;
            cam = Camera.main;
            target = new RenderTexture(1280, 720, 24);
            cam.targetTexture = target;
            frame = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            cam.enabled = false;
            Time.captureFramerate = mode == "Stress" ? 0 : 30;
            if (mode == "Stress")
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
            }
            if (mode == "Movie")
            {
                recording = true;
                mode = reels[0];
            }
            PrepareWorld();
        }

        private void PrepareWorld()
        {
            hits = 0;
            world = new GameWorld(new Balance());
            world.Connect("inspection", true);
            player = world.State.players[0];
            player.position = Map.SitePosition(Site.Gate);
            world.State.phase = DayPhase.Night;
            world.Execute(player.id, new GameAction { operation = 1, kind = ActionKind.Enter });
            player.position = new Vector3(0, 0, 4);
            var raid = world.State.raid;
            foreach (var e in raid.enemies) { e.phase = EnemyPhase.Defeated; e.looted = e.arrowsLooted = true; }
            if (mode == "Ember")
            {
                raid.bossUnlocked = true;
                var boss = raid.enemies[^1];
                boss.phase = EnemyPhase.Idle;
                boss.position = new Vector3(0, 0, 12);
                return;
            }
            if (mode is "Humans" or "Shop" or "Stress") return;
            if (mode == "Shaman")
            {
                raid.enemies[1].phase = EnemyPhase.Idle;
                raid.enemies[1].position = new Vector3(0, 0, 12.55f);
                return;
            }
            raid.enemies[0].phase = EnemyPhase.Idle;
            raid.enemies[0].position = new Vector3(0, 0, 7.3f);
        }

        private void LateUpdate()
        {
            try
            {
                if (!cam) Setup();
                if (mode == "Props")
                {
                    PropReview.Capture(view, world.State, player, cam);
                    Finish();
                }
                else if (mode is "Combat" or "CombatReel") Combat();
                else if (mode == "Dungeon")
                {
                    if (DungeonReview.Capture(view, world.State, player, cam, tick)) Finish();
                }
                else if (mode == "Customers")
                {
                    if (CustomerReview.Capture(view, world.State, player, cam)) Finish();
                }
                else if (mode == "Stress") Stress();
                else if (mode == "Shop") Shop();
                else if (mode == "Humans") Humans();
                else if (mode == "Goblins") Goblins();
                else Pilot();
                if (recording && tick >= 0 && enabled) Capture($"reel{frameId++:D4}");
                tick++;
            }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); enabled = false; }
        }

        private void Humans()
        {
            if (tick == 0)
            {
                world.Connect("partner", false);
                var other = world.State.players[1];
                other.zone = Zone.Raid;
                other.position = new Vector3(0, 0, 7.15f);
                other.yaw = 164;
            }
            var p = world.State.players[1];
            if (tick == 24)
            {
                Item[] armor = { Item.Boots, Item.Leggings, Item.Coat, Item.Helm };
                for (int i = 0; i < armor.Length; i++)
                    p.inventory.Add(new InventoryStack { item = (int)armor[i], count = 1, cell = InventoryLayout.ArmorStart + i });
            }
            p.guarding = tick >= 35 && tick < 60;
            p.crouched = tick >= 46 && tick < 60;
            if (tick == 60)
            {
                p.inventory.Remove(p.Quick(1));
                p.Quick(0).item = (int)Item.Greatblade;
            }
            if (tick == 74) p.swing = .36f;
            p.swing = Mathf.Max(0, p.swing - Step);
            if (tick == 95) p.carriedCrate = new Crate { id = 1 };
            view.Render(world.State, player, new Vector2(0, 13), Step, false);
            if (tick is 19 or 41 or 68 or 110) CountAssets();
            if (tick is 19 or 41 or 58 or 68 or 78 or 110) Capture(mode + tick);
            if (tick == 116) Finish();
        }

        private void Goblins()
        {
            var enemies = world.State.raid.enemies;
            for (int i = 0; i < 2; i++)
            {
                var e = enemies[i];
                e.position = new Vector3(i == 0 ? -.78f : .78f, 0, 7.1f);
                e.yaw = i == 0 ? 164 : 196;
                e.phase = tick < 30 ? EnemyPhase.Idle : tick < 60 ? EnemyPhase.Windup : EnemyPhase.Recovery;
                e.remaining = (60 - tick) * .95f / 30;
                e.swing = tick >= 60 ? Mathf.Max(.36f - (tick - 60) * Step, 0) : 0;
            }
            view.Render(world.State, player, new Vector2(0, 15), Step, false);
            if (tick is 21 or 49 or 60) Capture(mode + tick);
            if (tick == 78) Finish();
        }

        private void Pilot()
        {
            bool fire = mode == "Ember";
            var enemy = fire ? world.State.raid.enemies[^1] : world.State.raid.enemies[mode == "Shaman" ? 1 : 0];
            float hp = player.hp;
            if (tick >= 30) world.Tick(Step);
            if (hp > player.hp) hits++;
            view.Render(world.State, player, new Vector2(0, fire ? -2 : mode == "Shaman" ? 7 : 16), Step, false);
            if (tick is 15 or 40 or 65 or 93 or 106 or 121 or 128 or 145 || hp > player.hp)
            {
                Debug.Log($"REVIEW {tick} {enemy.phase} hp {player.hp} z {enemy.position.z}");
                Capture(mode + tick);
            }
            if (tick == (fire ? 154 : 109))
            {
                if (hits != 1) throw new Exception($"Expected one impact, got {hits}");
                Finish();
            }
        }

        private readonly string[] reels = { "Shop", "Humans", "Goblins", "Pilot", "Ember" };
        private bool recording;
        private int frameId, reel;

        private void Shop()
        {
            player.zone = Zone.Shop;
            player.position = new Vector3(3.88f, 0, 2.88f);
            world.State.customer ??= new Customer { id = 1, phase = CustomerPhase.Choosing };
            view.Render(world.State, player, new Vector2(45, 12), Step, false);
            if (tick == 30) { Capture("Supplier"); CountAssets(); }
            if (tick == 58) Finish();
        }

        private readonly List<double> samples = new();
        private int pass;
        private double start, previous;

        private void Stress()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (tick == 0)
            {
                world.Connect("partner", false);
                var partner = world.State.players[1];
                partner.zone = Zone.Raid;
                partner.position = new Vector3(-2, 0, 7.7f);
                partner.yaw = 155;
                Debug.Log($"DEVICE {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType} {target.width}x{target.height}");
                start = now;
            }
            bool full = pass > 0;
            var raid = world.State.raid;
            raid.bossUnlocked = true;
            world.State.players[1].online = full;
            for (int i = 0; i < raid.enemies.Length; i++)
            {
                var e = raid.enemies[i];
                float phase = Mathf.Repeat(Time.time * .61f + i * .29f, 1);
                e.phase = !full ? EnemyPhase.Defeated : phase < .51f ? EnemyPhase.Pursuit :
                    phase < .83f ? EnemyPhase.Windup : EnemyPhase.Recovery;
                e.remaining = (.83f - phase) / .32f * (e.kind == 2 ? 1.45f : .95f);
                e.swing = phase >= .83f ? (.999f - phase) / .169f * .36f : 0;
                e.position = new Vector3(i == 7 ? .6f : -4.5f + 1.55f*i, 0,
                    (i == 7 ? 12 : 9.9f + i%2) + .47f*Mathf.Cos(phase * 2 * Mathf.PI));
            }
            if (now - start > 1.4 && samples.Count == 0)
            {
                Capture(full ? "Stress" : "Baseline");
                if (full) CountAssets();
                File.WriteAllText(Folder + "phase.txt", full ? "crowd" : "empty");
                samples.Add(0);
            }
            else if (samples.Count > 0 && now - start > 1.85) samples.Add((now - previous) * 1000);
            previous = now;
            view.Render(world.State, player, new Vector2(0, 5), Time.deltaTime, false);
            cam.Render();
            if (now - start < 6.85 || samples.Count < 120) return;
            samples.RemoveAt(0);
            samples.Sort();
            Debug.Log(FormattableString.Invariant($"PERF full={full} n={samples.Count} mean={samples.Average():F3}ms p95={samples[(int)(samples.Count*.95)]:F3}ms fps={1000/samples.Average():F1}"));
            samples.Clear();
            if (full)
            {
                File.WriteAllText(Folder + "phase.txt", "end");
                foreach (var actor in FindObjectsByType<CharacterMotion>().GroupBy(m => m.name))
                {
                    if (actor.First().Wardrobe) MeasureFeet(actor.First());
                }
                Finish();
            }
            else { pass++; start = now; File.WriteAllText(Folder + "phase.txt", "warming"); }
        }

        private static void MeasureFeet(CharacterMotion actor)
        {
            Transform root = actor.transform.parent;
            root.gameObject.SetActive(false);
            root.gameObject.SetActive(true);
            bool goblin = actor.Wardrobe.Family == "Goblin";
            float stride = (goblin ? 1.01f : 1.24f) * actor.transform.lossyScale.y;
            float worst = 0;
            foreach (string tag in new[] { "L", "R" })
            {
                var foot = actor.GetComponentsInChildren<Transform>().First(t => t.name == "Foot." + tag);
                Vector3 anchor = default;
                bool planted = false;
                for (int i = 0; i <= 180; i++)
                {
                    float d = 2.25f * i / 60;
                    root.SetPositionAndRotation(new Vector3(0, 1, d), Quaternion.identity);
                    actor.Sample(root.position, true, 0, 0, 1f/60);
                    float phase = Mathf.Repeat(d / stride + (tag == "L" ? 0 : .5f), 1);
                    bool support = i > 40 && phase >= .05f && phase <= .50f;
                    if (support && !planted) anchor = foot.position;
                    if (support) worst = Mathf.Max(worst, Map.Distance(foot.position, anchor));
                    planted = support;
                }
                root.gameObject.SetActive(false);
                root.gameObject.SetActive(true);
            }
            Debug.Log(FormattableString.Invariant($"CONTACT {actor.name} support drift {worst * 1000:F2} mm"));
            if (worst > .04f) throw new Exception("Stance check failed " + actor.name);
        }

        private static void CountAssets()
        {
            var meshes = new HashSet<Mesh>();
            var textures = new HashSet<Texture2D>();
            var models = FindObjectsByType<CharacterMotion>();
            long total = 0;
            foreach (var actor in models)
            {
                long triangles = 0;
                int draws = 0;
                foreach (var r in actor.GetComponentsInChildren<Renderer>())
                {
                    if (!r.enabled || r is ParticleSystemRenderer) continue;
                    Mesh m = r is SkinnedMeshRenderer skin ? skin.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                    if (!m) continue;
                    meshes.Add(m);
                    for (int i = 0; i < m.subMeshCount; i++) triangles += m.GetIndexCount(i) / 3;
                    foreach (var mat in r.sharedMaterials)
                    {
                        if (mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") is Texture2D tex) textures.Add(tex);
                        draws++;
                    }
                }
                total += triangles;
                Debug.Log($"COST {actor.name} {triangles} tris {draws} sections");
            }
            long geometry = 0, atlas = 0;
            foreach (var m in meshes)
            {
                for (int i = 0; i < m.vertexBufferCount; i++) geometry += (long)m.GetVertexBufferStride(i)*m.vertexCount;
                for (int i = 0; i < m.subMeshCount; i++)
                    geometry += m.GetIndexCount(i) * (m.indexFormat == UnityEngine.Rendering.IndexFormat.UInt16 ? 2 : 4);
            }
            foreach (var tex in textures)
            {
                Debug.Log($"ATLAS {tex.name} {tex.width}x{tex.height} {tex.graphicsFormat} mips {tex.mipmapCount}");
                for (int i = 0; i < tex.mipmapCount; i++)
                    atlas += UnityEngine.Experimental.Rendering.GraphicsFormatUtility.ComputeMipmapSize(
                        Math.Max(tex.width >> i, 1), Math.Max(tex.height >> i, 1), tex.graphicsFormat);
            }
            Debug.Log($"BUDGET {models.Length} actors {total} tris, {geometry} mesh bytes {atlas} texture bytes");
        }

        private void Capture(string name)
        {
            RenderTexture previous = RenderTexture.active;
            cam.Render();
            RenderTexture.active = target;
            frame.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            File.WriteAllBytes(Folder + name + ".jpg", frame.EncodeToJPG(94));
            RenderTexture.active = previous;
        }

        private void Finish()
        {
            Debug.Log("REVIEW PASSED " + mode);
            if (recording && ++reel < reels.Length)
            {
                mode = reels[reel];
                tick = -1;
                PrepareWorld();
                return;
            }
            if (recording) File.WriteAllText(Folder + "length.txt", frameId.ToString());
            enabled = false;
            cam.targetTexture = null;
            target.Release();
            Destroy(frame);
            EditorApplication.Exit(0);
        }
    }
}
#endif
