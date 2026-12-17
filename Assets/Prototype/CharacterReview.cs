#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DungeonsNShops
{
    // A disposable world drives the actual scene, presenter, camera and damage code.
    internal sealed class CharacterReview : MonoBehaviour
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
            Time.captureFramerate = 30;
            world = new GameWorld(new Balance());
            world.Connect("inspection", true);
            player = world.State.players[0];
            player.position = Map.SitePosition(Site.Gate);
            world.State.phase = DayPhase.Night;
            world.Execute(player.id, new GameAction { operation = 1, kind = ActionKind.Enter });
            player.position = new Vector3(0, 0, 4);
            var raid = world.State.raid;
            foreach (var e in raid.enemies) { e.phase = EnemyPhase.Defeated; e.looted = true; }
            if (mode == "Ember")
            {
                raid.bossUnlocked = true;
                var boss = raid.enemies[^1];
                boss.phase = EnemyPhase.Idle;
                boss.position = new Vector3(0, 0, 12);
                return;
            }
            if (mode == "Humans") return;
            raid.enemies[0].phase = EnemyPhase.Idle;
            raid.enemies[0].position = new Vector3(0, 0, 7.3f);
        }

        private void LateUpdate()
        {
            try
            {
                if (tick == 0) Setup();
                if (mode == "Humans") Humans();
                else if (mode == "Goblins") Goblins();
                else Pilot();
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
            var enemy = fire ? world.State.raid.enemies[^1] : world.State.raid.enemies[0];
            float hp = player.hp;
            if (tick >= 30) world.Tick(Step);
            if (hp > player.hp) hits++;
            view.Render(world.State, player, new Vector2(0, fire ? -2 : 16), Step, false);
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
            enabled = false;
            cam.targetTexture = null;
            target.Release();
            Destroy(frame);
            EditorApplication.Exit(0);
        }
    }
}
#endif
