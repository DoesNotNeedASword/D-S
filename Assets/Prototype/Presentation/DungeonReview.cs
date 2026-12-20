#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEngine;

namespace DungeonsNShops
{
    internal static class DungeonReview
    {
        private static GameWorld simulation;
        private static Vector3 pawDuringStride;

        public static bool Capture(Blockout view, WorldState state, PlayerState player, Camera camera, int tick)
        {
            if (tick == 0)
            {
                var raid = state.raid = new RaidState { id = 1, seed = 41903 };
                raid.enemies = raid.Plan.Spawn();
                player.zone = Zone.Raid;
                camera.fieldOfView = 68;
                Shot("Fork", Map.RaidSpawn, 3);
                raid.wing = RaidWing.Settlement;
                Shot("Locked", Map.RaidSpawn, 3);
                raid.wing = RaidWing.Unchosen;
                Shot("Exit", Map.RaidSpawn + Vector3.forward * 3, 5, 180);
                Vector3 camp = raid.enemies[1].position - Vector3.forward * 3;
                Shot("Settlement", camp + new Vector3(0, .4f, -5.85f), 10);
                Shot("Wilds", raid.enemies[4].position + new Vector3(0, .4f, -5.9f), 14);
                Shot("Wolf", raid.enemies[4].position - Vector3.forward * 2.9f, 19);
                Shot("Gate", new Vector3(0, 0, 45.6f), 9);
                var hunter = raid.enemies[0];
                hunter.phase = EnemyPhase.Defeated;
                Shot("Trophy", hunter.position - Vector3.forward * 1.55f, 42);
                Debug.Log($"DUNGEON seed={raid.seed}, enemies={raid.enemies.Length}, pickups={raid.Plan.Pickups.Count}");

                // Set the explorer's actual wing before the save migration infers it from the position.
                player.position = raid.enemies[4].position - Vector3.forward * 4.2f;
                simulation = new GameWorld(new Balance(), state);
                simulation.Connect(player.id, true);
                camera.fieldOfView = 49;
                return false;
            }

            // Advance on separate Unity frames so each pose receives a new skinning pass.
            const float dt = 1f / 30;
            var wolf = state.raid.enemies[4];
            simulation.Tick(dt);
            view.Render(state, player, Vector2.zero, dt, false);
            camera.transform.position = wolf.position + new Vector3(-2.05f, .79f, -1.12f);
            camera.transform.LookAt(wolf.position + Vector3.up * .6f);
            if (tick == 13)
            {
                if (wolf.phase != EnemyPhase.Pursuit) throw new System.Exception($"Expected pursuit, got {wolf.phase} at {wolf.position} vs {player.position} online={player.online}, zone={player.zone}, wing={state.raid.wing}");
                pawDuringStride = Forepaw(wolf);
                Save(camera, "WolfRun");
            }
            if (wolf.swing > 0 && player.hp == 88)
            {
                float shift = Vector3.Distance(pawDuringStride, Forepaw(wolf));
                Save(camera, "WolfAttack");
                Debug.Log($"WOLF: pursuit, windup and contact at tick {tick}, paw displacement {shift} m");
                if (shift < .015f) throw new System.Exception("Wolf pose did not change");
                simulation.Dispose();
                simulation = null;
                return true;
            }
            if (tick > 90) throw new System.Exception("Expected one wolf hit");
            return false;

            void Shot(string name, Vector3 point, float pitch, float yaw = 0)
            {
                player.position = point;
                view.Render(state, player, new Vector2(yaw, pitch), 1f, false);
                Save(camera, name);
            }
        }

        private static Vector3 Forepaw(Enemy wolf)
        {
            var actor = Object.FindObjectsByType<CharacterMotion>()
                .First(m => m.name == "Wolf Base" && Map.Distance(m.transform.position, wolf.position) < .1f);
            var paw = actor.GetComponentsInChildren<Transform>().First(t => t.name == "Forepaw.R");
            return actor.transform.InverseTransformPoint(paw.position);
        }

        private static void Save(Camera camera, string name)
        {
            const string folder = "Logs/Dungeon";
            Directory.CreateDirectory(folder);
            var target = camera.targetTexture;
            var frame = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                camera.Render();
                camera.Render();
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                File.WriteAllBytes($"{folder}/{name}.jpg", frame.EncodeToJPG(95));
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(frame);
            }
        }
    }
}
#endif
