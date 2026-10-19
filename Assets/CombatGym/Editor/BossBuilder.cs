using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace Jimmy.Combat.Editor
{
    // Adds Willy and his arena to the open scene (undoable). Tuning assets are created once and never overwritten.
    public static class BossBuilder
    {
        private const string Settings = "Assets/CombatGym/Settings/";
        private const string Materials = "Assets/CombatGym/Materials/";

        [MenuItem("Jimmy/Combat Gym/Add Boss (Willy)", false, 2)]
        public static void AddWilly() => Selection.activeGameObject = Create(MobileEnemyBuilder.SpawnPoint());

        public static GameObject Create(Vector3 ground)
        {
            var bossSettings = BossAsset();
            var health = Asset<HealthSettings>("Willy health", x =>
            {
                x.maximumHealth = 560; x.instantDeath = false; x.corpseMass = 300; x.minimumDeathVelocity = 2;
                x.deathLift = 1; x.corpseAngularDamping = 1; x.corpseMaximumAngularSpeed = 4;
            });
            var steel = Load("Steel"); var orange = Load("Boost orange"); var red = Load("Warning red"); var amber = Load("Amber FX");

            // ---- Arena: trigger + exit barriers + reinforcement spawn points; one empty wave held open by the boss.
            var arena = new GameObject("Willy Arena"); arena.transform.position = ground;
            Undo.RegisterCreatedObjectUndo(arena, "Add boss Willy");
            var trigger = arena.AddComponent<BoxCollider>();
            trigger.isTrigger = true; trigger.size = new Vector3(30, 8, 30); trigger.center = new Vector3(0, 4, 0);
            var director = arena.AddComponent<EncounterDirector>();
            director.roster = EncounterBuilder.EnsureRoster(false); director.showHud = false; // the boss bar is the HUD here
            director.waves.Add(new EncounterWave { name = "Boss", delayBeforeWave = 0 });
            foreach (var (name, x) in new[] { ("Exit West", -15f), ("Exit East", 15f) })
            {
                var barrier = EncounterBuilder.Barrier(arena.transform, name, new Vector3(x, 2, 0), steel);
                barrier.transform.localScale = new Vector3(1, 4, 8);
                director.lockdown.Add(barrier);
            }
            var left = EncounterBuilder.Point(arena.transform, "Reinforcements L", new Vector3(-8, 0, 5), red);
            var right = EncounterBuilder.Point(arena.transform, "Reinforcements R", new Vector3(8, 0, 5), red);

            // ---- Willy: kinematic heavy mech, ~2.5x a regular enemy, pivot at the feet.
            var boss = new GameObject("Willy (boss)");
            boss.transform.SetParent(arena.transform, false); boss.transform.localPosition = new Vector3(0, 0, 8);
            boss.transform.rotation = Quaternion.LookRotation(-arena.transform.forward);
            var body = boss.AddComponent<Rigidbody>(); body.isKinematic = true; body.mass = health.corpseMass;
            var capsule = boss.AddComponent<CapsuleCollider>(); capsule.center = new Vector3(0, 2.5f, 0); capsule.height = 5; capsule.radius = 1.4f;
            var agent = boss.AddComponent<NavMeshAgent>();
            agent.baseOffset = 0; agent.radius = 1.4f; agent.height = 5; agent.speed = bossSettings.moveSpeed;
            agent.acceleration = 12; agent.angularSpeed = 0; agent.avoidancePriority = 30;
            boss.AddComponent<CombatHealth>().settings = health;
            boss.AddComponent<PhysicsDeath>();
            var willy = boss.AddComponent<WillyBossController>();
            willy.settings = bossSettings; willy.encounter = director; willy.fxMaterial = red; willy.rocketMaterial = amber != null ? amber : orange;
            var player = UnityEngine.Object.FindAnyObjectByType<PlayerCombat>();
            if (player != null) willy.target = player.transform;
            willy.reinforcements.Add(EncounterBuilder.Spawn(EnemyType.Melee, left, 0));
            willy.reinforcements.Add(EncounterBuilder.Spawn(EnemyType.Melee, right, 0.35f));

            var visual = new GameObject("Visual").transform; visual.SetParent(boss.transform, false);
            willy.visualRoot = visual;
            Part(visual, "Hips", PrimitiveType.Cube, new Vector3(0, 1.75f, 0), new Vector3(2.0f, 0.8f, 1.4f), steel);
            Part(visual, "Leg L", PrimitiveType.Capsule, new Vector3(-0.7f, 0.85f, 0), new Vector3(0.9f, 0.85f, 0.9f), steel);
            Part(visual, "Leg R", PrimitiveType.Capsule, new Vector3(0.7f, 0.85f, 0), new Vector3(0.9f, 0.85f, 0.9f), steel);
            Part(visual, "Torso", PrimitiveType.Cube, new Vector3(0, 3.05f, 0), new Vector3(2.6f, 1.9f, 1.8f), steel);
            Part(visual, "Head", PrimitiveType.Cube, new Vector3(0, 4.45f, 0.1f), new Vector3(1.2f, 0.8f, 1.1f), steel);
            var podL = Part(visual, "Pod L", PrimitiveType.Cube, new Vector3(-1.75f, 3.85f, 0), new Vector3(0.8f, 0.8f, 1.3f), orange);
            var podR = Part(visual, "Pod R", PrimitiveType.Cube, new Vector3(1.75f, 3.85f, 0), new Vector3(0.8f, 0.8f, 1.3f), orange);
            willy.eye = Part(visual, "Eye", PrimitiveType.Sphere, new Vector3(0, 4.5f, 0.65f), Vector3.one * 0.45f, red).GetComponent<Renderer>();
            willy.launchers = new[] { Muzzle(podL, "Launcher L"), Muzzle(podR, "Launcher R") };

            MobileEnemyBuilder.EnsureNavMeshSurface();
            EditorSceneManager.MarkSceneDirty(arena.scene);
            Debug.Log("Willy added: fit the arena trigger/barriers to the room, re-bake the NavMesh, then walk in.", arena);
            return boss;
        }

        // Visual pieces have no colliders: the root capsule is the single hit volume, so every weapon damages the same CombatHealth.
        private static Transform Part(Transform parent, string name, PrimitiveType shape, Vector3 position, Vector3 scale, Material material)
        {
            var obj = GameObject.CreatePrimitive(shape); obj.name = name;
            UnityEngine.Object.DestroyImmediate(obj.GetComponent<Collider>());
            obj.transform.SetParent(parent, false); obj.transform.localPosition = position; obj.transform.localScale = scale;
            if (material != null) obj.GetComponent<Renderer>().sharedMaterial = material;
            return obj.transform;
        }
        private static Transform Muzzle(Transform pod, string name)
        {
            var muzzle = new GameObject(name).transform; muzzle.SetParent(pod.parent, false);
            muzzle.localPosition = pod.localPosition + new Vector3(0, 0, 0.8f);
            return muzzle;
        }

        public static BossSettings BossAsset()
        {
            var blast = Asset<ExplosionSettings>("Willy death blast", x => { x.radius = 4; x.damage = 6; x.impulse = 10; x.upwardBias = 0.4f; });
            var final = Asset<ExplosionSettings>("Willy final blast", x => { x.radius = 7; x.damage = 12; x.impulse = 22; x.upwardBias = 0.5f; });
            return Asset<BossSettings>("Willy boss", x => { x.deathExplosion = blast; x.finalExplosion = final; });
        }

        private static Material Load(string name) => AssetDatabase.LoadAssetAtPath<Material>(Materials + name + ".mat");

        private static T Asset<T>(string name, Action<T> configure) where T : ScriptableObject
        {
            string path = Settings + name + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>(); configure(asset);
            AssetDatabase.CreateAsset(asset, path); AssetDatabase.SaveAssets();
            return asset;
        }
    }
}
