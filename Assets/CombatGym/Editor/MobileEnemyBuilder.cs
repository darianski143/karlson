using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace Jimmy.Combat.Editor
{
    public enum EnemyArchetype { Generic, MeleeRusher, PistolGrunt, ShotgunEnforcer }

    // Adds ONE enemy of the chosen archetype to the open scene (undoable). Does not rebuild or reset existing content.
    // Archetype tuning lives in Assets/CombatGym/Settings/EnemySettings_*.asset and EnemyHealth_*.asset;
    // the presets below are only used to create a missing asset or by "Reset Archetype Settings".
    public static class MobileEnemyBuilder
    {
        private const string Settings = "Assets/CombatGym/Settings/";
        private const string Materials = "Assets/CombatGym/Materials/";
        private const string Menu = "Jimmy/Combat Gym/Add Enemy/";

        [MenuItem(Menu + "Melee Rusher", false, 10)] public static void AddRusher() => Add(EnemyArchetype.MeleeRusher, false);
        [MenuItem(Menu + "Pistol Grunt", false, 11)] public static void AddGrunt() => Add(EnemyArchetype.PistolGrunt, false);
        [MenuItem(Menu + "Shotgun Enforcer", false, 12)] public static void AddEnforcer() => Add(EnemyArchetype.ShotgunEnforcer, false);
        [MenuItem(Menu + "Generic Mobile Enemy", false, 13)] public static void AddGeneric() => Add(EnemyArchetype.Generic, false);
        [MenuItem(Menu + "Ragdoll Dummy/Melee Rusher", false, 30)] public static void AddRusherRagdoll() => Add(EnemyArchetype.MeleeRusher, true);
        [MenuItem(Menu + "Ragdoll Dummy/Pistol Grunt", false, 31)] public static void AddGruntRagdoll() => Add(EnemyArchetype.PistolGrunt, true);
        [MenuItem(Menu + "Ragdoll Dummy/Shotgun Enforcer", false, 32)] public static void AddEnforcerRagdoll() => Add(EnemyArchetype.ShotgunEnforcer, true);
        [MenuItem(Menu + "Ragdoll Dummy/Generic Mobile Enemy", false, 33)] public static void AddGenericRagdoll() => Add(EnemyArchetype.Generic, true);

        [MenuItem(Menu + "Reset Archetype Settings To Defaults", false, 50)]
        public static void ResetArchetypeSettings()
        {
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog("Reset enemy archetypes",
                "Overwrite EnemySettings_* and EnemyHealth_* (Melee, Pistol, Shotgun) with the default presets?", "Reset", "Cancel")) return;
            foreach (EnemyArchetype archetype in Enum.GetValues(typeof(EnemyArchetype)))
            {
                if (archetype == EnemyArchetype.Generic) continue;
                Preset(archetype, out var settingsName, out var healthName, out var configureSettings, out var configureHealth, out _, out _);
                Apply(settingsName, configureSettings); Apply(healthName, configureHealth);
            }
            AssetDatabase.SaveAssets();
        }

        private static void Add(EnemyArchetype archetype, bool ragdoll) => Select(Create(archetype, ragdoll, SpawnPoint()));

        // Single source of the archetype numbers (mirrored in the generated .asset files).
        private static void Preset(EnemyArchetype archetype, out string settingsName, out string healthName,
            out Action<EnemySettings> settings, out Action<HealthSettings> health, out float radius, out Color color)
        {
            switch (archetype)
            {
                case EnemyArchetype.MeleeRusher: // fast, closes to contact, quick 0.3 s swing that commits after the lock
                    settingsName = "EnemySettings_Melee"; healthName = "EnemyHealth_Melee"; radius = 0.4f; color = new Color(0.85f, 0.15f, 0.1f);
                    settings = x => { x.range = 20f; x.windup = 0.3f; x.aimLockDuration = 0.12f; x.recovery = 0.9f; x.damage = 25f; x.impulse = 6f; x.eyeOffset = new Vector3(0f, 0.7f, 0f); x.attackKind = EnemyAttackKind.Melee; x.attackHold = 0.2f; x.postAttackPause = 0.25f; x.meleeRange = 2f; x.meleeRadius = 0.6f; x.advanceDuringWindup = true; x.windupMoveScale = 0.7f; x.visionConeDegrees = 140f; x.memoryDuration = 5f; x.searchDuration = 3f; x.patrolSpeed = 3f; x.chaseSpeed = 8.5f; x.repositionSpeed = 8.5f; x.turnSpeed = 720f; x.preferredDistance = 1.2f; x.tooCloseDistance = 0f; x.stunDuration = 0.6f; x.throwStunDuration = 1.2f; x.flinchDuration = 0.2f; x.knockbackScale = 1.2f; };
                    health = x => { x.maximumHealth = 50f; x.corpseMass = 12f; };
                    return;
                case EnemyArchetype.PistolGrunt: // holds 8-12 m, strafes, precise 0.6 s hitscan with 0.25 s lock
                    settingsName = "EnemySettings_Pistol"; healthName = "EnemyHealth_Pistol"; radius = 0.45f; color = new Color(0.95f, 0.72f, 0.15f);
                    settings = x => { x.range = 22f; x.windup = 0.6f; x.aimLockDuration = 0.25f; x.recovery = 1.4f; x.damage = 12f; x.impulse = 1f; x.eyeOffset = new Vector3(0f, 0.7f, 0f); x.attackKind = EnemyAttackKind.Hitscan; x.visionConeDegrees = 110f; x.chaseSpeed = 5f; x.repositionSpeed = 7f; x.preferredDistance = 10f; x.tooCloseDistance = 7f; x.strafeDistance = 3f; x.retreatDistance = 2.5f; x.repositionCooldown = 1.8f; x.repositionMaxTime = 1f; x.strafeWhileEngaged = true; };
                    health = x => { x.maximumHealth = 40f; x.corpseMass = 15f; };
                    return;
                case EnemyArchetype.ShotgunEnforcer: // slow, tanky, 7-pellet volley with heavy knockback, resists being pushed
                    settingsName = "EnemySettings_Shotgun"; healthName = "EnemyHealth_Shotgun"; radius = 0.6f; color = new Color(0.35f, 0.25f, 0.55f);
                    settings = x => { x.range = 16f; x.windup = 0.9f; x.aimLockDuration = 0.3f; x.recovery = 2.4f; x.damage = 7f; x.impulse = 1.2f; x.eyeOffset = new Vector3(0f, 0.85f, 0f); x.attackKind = EnemyAttackKind.Hitscan; x.pellets = 7; x.spreadDegrees = 5f; x.attackHold = 0.25f; x.postAttackPause = 0.6f; x.visionConeDegrees = 100f; x.patrolSpeed = 1.8f; x.chaseSpeed = 3.5f; x.repositionSpeed = 4f; x.turnSpeed = 220f; x.preferredDistance = 7f; x.tooCloseDistance = 3f; x.strafeDistance = 2f; x.retreatDistance = 2.5f; x.repositionCooldown = 3.5f; x.stunDamageThreshold = 60f; x.stunDuration = 0.4f; x.throwStunDuration = 0.7f; x.flinchDuration = 0.1f; x.knockbackScale = 0.35f; };
                    health = x => { x.maximumHealth = 120f; x.corpseMass = 40f; x.minimumDeathVelocity = 3.5f; };
                    return;
                default:
                    settingsName = "Mobile enemy"; healthName = "Mobile enemy health"; radius = 0.45f; color = new Color(0.92f, 0.43f, 0.12f);
                    settings = x => { x.range = 24; x.windup = 0.9f; x.aimLockDuration = 0.25f; x.recovery = 1.8f; x.damage = 15; x.impulse = 1.5f; x.eyeOffset = new Vector3(0, 0.7f, 0); x.visionConeDegrees = 110; x.attackKind = EnemyAttackKind.Hitscan; };
                    health = x => { x.maximumHealth = 100; x.instantDeath = false; x.corpseMass = 15; };
                    return;
            }
        }

        // prefabTemplate: no undo, no target, no patrol route, no NavMeshSurface — for EncounterBuilder's prefab bake.
        public static GameObject Create(EnemyArchetype archetype, bool ragdoll, Vector3 ground, bool prefabTemplate = false)
        {
            Preset(archetype, out var settingsName, out var healthName, out var configureSettings, out var configureHealth, out float radius, out var color);
            var settings = Asset(settingsName, configureSettings); var healthSettings = Asset(healthName, configureHealth);
            var red = AssetDatabase.LoadAssetAtPath<Material>(Materials + "Warning red.mat");
            var body = BodyMaterial(archetype, color);
            string label = archetype == EnemyArchetype.Generic ? "Mobile enemy" : ObjectNames.NicifyVariableName(archetype.ToString());

            var root = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            root.name = ragdoll ? label + " (ragdoll dummy)" : label;
            root.transform.position = ground + Vector3.up; // capsule pivot is its centre: height 2 -> baseOffset 1
            if (!prefabTemplate) Undo.RegisterCreatedObjectUndo(root, "Add enemy");
            // Root stays unscaled (NavMeshAgent dimensions follow it); width lives on the collider and a child visual.
            root.GetComponent<CapsuleCollider>().radius = radius;
            root.GetComponent<Renderer>().enabled = false;
            if (!ragdoll)
            {
                var visual = GameObject.CreatePrimitive(PrimitiveType.Capsule); visual.name = "Body";
                UnityEngine.Object.DestroyImmediate(visual.GetComponent<Collider>());
                visual.transform.SetParent(root.transform, false); visual.transform.localScale = new Vector3(radius * 2, 1, radius * 2);
                if (body != null) visual.GetComponent<Renderer>().sharedMaterial = body;
            }

            var rigidbody = root.AddComponent<Rigidbody>(); rigidbody.isKinematic = true; rigidbody.mass = healthSettings.corpseMass;
            var agent = root.AddComponent<NavMeshAgent>();
            agent.baseOffset = 1; agent.radius = radius; agent.height = 2; agent.acceleration = archetype == EnemyArchetype.MeleeRusher ? 50 : 30;
            agent.angularSpeed = 0; agent.autoBraking = true;
            root.AddComponent<CombatHealth>().settings = healthSettings;
            root.AddComponent<PhysicsImpulseBody>();
            root.AddComponent<PhysicsDeath>();
            root.AddComponent<EnemyLocomotion>();
            var ai = root.AddComponent<CombatEnemy>(); ai.settings = settings;
            var player = prefabTemplate ? null : UnityEngine.Object.FindAnyObjectByType<PlayerCombat>();
            if (player != null) ai.target = player.transform;
            else if (!prefabTemplate) Debug.LogWarning(label + ": no PlayerCombat in scene — assign CombatEnemy.target manually.", root);

            var beam = new GameObject("Attack telegraph").AddComponent<LineRenderer>();
            beam.transform.SetParent(root.transform, false);
            beam.sharedMaterial = red; beam.startWidth = beam.endWidth = archetype == EnemyArchetype.ShotgunEnforcer ? 0.05f : 0.03f; beam.enabled = false;
            beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ai.warningBeam = beam;
            var telegraph = root.AddComponent<EnemyTelegraph>(); telegraph.beam = beam;
            if (archetype == EnemyArchetype.ShotgunEnforcer) telegraph.orbMaxScale = 0.5f;

            if (ragdoll) BuildDummy(root, body);
            if (prefabTemplate) return root;
            var route = new GameObject(root.name + " route").transform; route.position = ground;
            Undo.RegisterCreatedObjectUndo(route.gameObject, "Add enemy");
            ai.waypoints = new[] { Waypoint(route, ground + new Vector3(-4, 0, 0), 0), Waypoint(route, ground + new Vector3(4, 0, 0), 1) };
            EnsureNavMeshSurface();
            EditorSceneManager.MarkSceneDirty(root.scene);
            return root;
        }

        // Per-archetype tint, copied from the greybox orange so it keeps the project's URP shader.
        private static Material BodyMaterial(EnemyArchetype archetype, Color color)
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>(Materials + "Boost orange.mat");
            if (archetype == EnemyArchetype.Generic || source == null) return source;
            string path = Materials + "Enemy " + ObjectNames.NicifyVariableName(archetype.ToString()).ToLowerInvariant() + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(source);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static Transform Waypoint(Transform route, Vector3 position, int index)
        {
            var point = new GameObject("Waypoint " + index).transform; point.SetParent(route); point.position = position; return point;
        }

        // Six-bone primitive ragdoll. Bones start kinematic (PhysicsDeath.Awake also enforces it) and follow the agent.
        private static void BuildDummy(GameObject root, Material material)
        {
            root.GetComponent<Renderer>().enabled = false; // bones are the visual; the capsule stays as the alive collider
            var rig = new GameObject("Ragdoll").transform; rig.SetParent(root.transform, false);
            // Flat hierarchy under "Ragdoll": joints link the bodies, so no bone inherits another bone's scale.
            var pelvis = Bone(rig, "Pelvis", PrimitiveType.Cube, new Vector3(0, -0.05f, 0), new Vector3(0.45f, 0.3f, 0.25f), 4, null, material);
            var chest = Bone(rig, "Chest", PrimitiveType.Cube, new Vector3(0, 0.4f, 0), new Vector3(0.5f, 0.5f, 0.28f), 4, pelvis, material);
            Bone(rig, "Head", PrimitiveType.Sphere, new Vector3(0, 0.85f, 0), Vector3.one * 0.34f, 1.5f, chest, material);
            Bone(rig, "Arm L", PrimitiveType.Capsule, new Vector3(-0.36f, 0.3f, 0), new Vector3(0.18f, 0.35f, 0.18f), 1.2f, chest, material);
            Bone(rig, "Arm R", PrimitiveType.Capsule, new Vector3(0.36f, 0.3f, 0), new Vector3(0.18f, 0.35f, 0.18f), 1.2f, chest, material);
            Bone(rig, "Leg L", PrimitiveType.Capsule, new Vector3(-0.13f, -0.6f, 0), new Vector3(0.2f, 0.42f, 0.2f), 2, pelvis, material);
            Bone(rig, "Leg R", PrimitiveType.Capsule, new Vector3(0.13f, -0.6f, 0), new Vector3(0.2f, 0.42f, 0.2f), 2, pelvis, material);
        }

        private static Rigidbody Bone(Transform parent, string name, PrimitiveType shape, Vector3 localPosition, Vector3 scale,
            float mass, Rigidbody connected, Material material)
        {
            var obj = GameObject.CreatePrimitive(shape); obj.name = name;
            obj.transform.SetParent(parent, false); obj.transform.localPosition = localPosition;
            obj.transform.localScale = scale;
            if (material != null) obj.GetComponent<Renderer>().sharedMaterial = material;
            var body = obj.AddComponent<Rigidbody>(); body.mass = mass; body.isKinematic = true;
            if (connected != null)
            {
                var joint = obj.AddComponent<CharacterJoint>(); joint.connectedBody = connected; joint.enableProjection = true;
                joint.lowTwistLimit = new SoftJointLimit { limit = -25 }; joint.highTwistLimit = new SoftJointLimit { limit = 25 };
                joint.swing1Limit = new SoftJointLimit { limit = 40 }; joint.swing2Limit = new SoftJointLimit { limit = 30 };
            }
            return body;
        }

        // Adds a NavMeshSurface (AI Navigation package) when the scene has none, via reflection so no asmdef reference is needed.
        public static void EnsureNavMeshSurface()
        {
            var type = Type.GetType("Unity.AI.Navigation.NavMeshSurface, Unity.AI.Navigation");
            if (type == null) { Debug.LogWarning("AI Navigation package not found: add a NavMeshSurface and bake manually."); return; }
            if (UnityEngine.Object.FindAnyObjectByType(type) != null) return;
            var host = new GameObject("NavMesh");
            Undo.RegisterCreatedObjectUndo(host, "Add NavMeshSurface");
            host.AddComponent(type);
            Debug.Log("Added 'NavMesh' (NavMeshSurface). Select it and press Bake before entering Play Mode.", host);
        }

        public static Vector3 SpawnPoint()
        {
            var view = SceneView.lastActiveSceneView;
            Vector3 origin = view != null ? view.pivot : Vector3.zero;
            return Physics.Raycast(origin + Vector3.up * 50, Vector3.down, out var hit, 200, ~0, QueryTriggerInteraction.Ignore) ? hit.point : origin;
        }
        private static void Select(GameObject obj) { Selection.activeGameObject = obj; }

        private static void Apply<T>(string name, Action<T> configure) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(Settings + name + ".asset");
            if (asset == null) { Asset(name, configure); return; }
            var fresh = ScriptableObject.CreateInstance<T>(); configure(fresh);
            Undo.RecordObject(asset, "Reset enemy archetype");
            EditorUtility.CopySerialized(fresh, asset); asset.name = name;
            UnityEngine.Object.DestroyImmediate(fresh);
            EditorUtility.SetDirty(asset);
        }

        private static T Asset<T>(string name, Action<T> configure) where T : ScriptableObject
        {
            string path = Settings + name + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset; // never overwrite tuning the user already changed
            asset = ScriptableObject.CreateInstance<T>(); configure?.Invoke(asset);
            AssetDatabase.CreateAsset(asset, path); AssetDatabase.SaveAssets();
            return asset;
        }
    }
}
