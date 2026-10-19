using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace Jimmy.Combat.Editor
{
    // Creates a ready-to-tune arena in the open scene (MovementGym, RelayBreach or any other) and the enemy prefabs it spawns.
    // Adds content only; never rebuilds the scene.
    public static class EncounterBuilder
    {
        private const string Prefabs = "Assets/CombatGym/Prefabs";
        private const string RosterPath = "Assets/CombatGym/Settings/Enemy roster.asset";
        private const string Materials = "Assets/CombatGym/Materials/";

        [MenuItem("Jimmy/Combat Gym/Create Combat Encounter", false, 0)]
        public static void CreateEncounter() => Selection.activeGameObject = Create(MobileEnemyBuilder.SpawnPoint());

        [MenuItem("Jimmy/Combat Gym/Rebuild Enemy Prefabs", false, 1)]
        public static void RebuildPrefabs()
        {
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog("Rebuild enemy prefabs",
                "Overwrite Enemy_Melee / Enemy_Pistol / Enemy_Shotgun prefabs from the archetype builder? Manual prefab edits are lost.", "Rebuild", "Cancel")) return;
            EnsureRoster(true);
        }

        public static EnemyRoster EnsureRoster(bool rebuild)
        {
            if (!AssetDatabase.IsValidFolder(Prefabs)) AssetDatabase.CreateFolder("Assets/CombatGym", "Prefabs");
            var roster = AssetDatabase.LoadAssetAtPath<EnemyRoster>(RosterPath);
            if (roster == null) { roster = ScriptableObject.CreateInstance<EnemyRoster>(); AssetDatabase.CreateAsset(roster, RosterPath); }
            roster.melee = Prefab(EnemyArchetype.MeleeRusher, "Enemy_Melee", rebuild, roster.melee);
            roster.pistol = Prefab(EnemyArchetype.PistolGrunt, "Enemy_Pistol", rebuild, roster.pistol);
            roster.shotgun = Prefab(EnemyArchetype.ShotgunEnforcer, "Enemy_Shotgun", rebuild, roster.shotgun);
            EditorUtility.SetDirty(roster); AssetDatabase.SaveAssets();
            return roster;
        }

        private static GameObject Prefab(EnemyArchetype archetype, string name, bool rebuild, GameObject current)
        {
            string path = $"{Prefabs}/{name}.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!rebuild && current != null) return current;       // keep whatever the roster points at
            if (!rebuild && existing != null) return existing;
            var template = MobileEnemyBuilder.Create(archetype, false, Vector3.zero, prefabTemplate: true);
            try
            {
                template.name = name; template.transform.position = Vector3.zero;
                return PrefabUtility.SaveAsPrefabAsset(template, path);
            }
            finally { Object.DestroyImmediate(template); }
        }

        public static GameObject Create(Vector3 ground)
        {
            var roster = EnsureRoster(false);
            var red = AssetDatabase.LoadAssetAtPath<Material>(Materials + "Warning red.mat");
            var steel = AssetDatabase.LoadAssetAtPath<Material>(Materials + "Steel.mat");

            var root = new GameObject("Combat Encounter");
            Undo.RegisterCreatedObjectUndo(root, "Create combat encounter");
            root.transform.position = ground;
            var trigger = root.AddComponent<BoxCollider>();
            trigger.isTrigger = true; trigger.size = new Vector3(18, 4, 18); trigger.center = new Vector3(0, 2, 0);
            var director = root.AddComponent<EncounterDirector>();
            director.roster = roster;

            var a = Point(root.transform, "Spawn A", new Vector3(-6, 0, 6), red);
            var b = Point(root.transform, "Spawn B", new Vector3(6, 0, 6), red);
            var c = Point(root.transform, "Spawn C", new Vector3(-6, 0, -6), red);
            var d = Point(root.transform, "Spawn D", new Vector3(6, 0, -6), red);
            var e = Point(root.transform, "Spawn E", new Vector3(0, 0, 8), red);

            director.lockdown.Add(Barrier(root.transform, "Barrier West", new Vector3(-9.5f, 1.5f, 0), steel));
            director.lockdown.Add(Barrier(root.transform, "Barrier East", new Vector3(9.5f, 1.5f, 0), steel));

            director.waves.Add(Wave("Wave 1", 0, 0,
                Spawn(EnemyType.Pistol, a, 0), Spawn(EnemyType.Pistol, b, 0.25f), Spawn(EnemyType.Melee, e, 0.6f)));
            director.waves.Add(Wave("Wave 2", 1.5f, 0,
                Spawn(EnemyType.Shotgun, e, 0), Spawn(EnemyType.Melee, c, 0.4f), Spawn(EnemyType.Melee, d, 0.8f), Spawn(EnemyType.Pistol, a, 1.2f)));

            MobileEnemyBuilder.EnsureNavMeshSurface();
            EditorSceneManager.MarkSceneDirty(root.scene);
            Debug.Log("Combat Encounter created: move/resize the trigger, spawn points and barriers to fit the room, then re-bake the NavMesh.", root);
            return root;
        }

        internal static EncounterSpawnPoint Point(Transform parent, string name, Vector3 local, Material material)
        {
            var obj = new GameObject(name); obj.transform.SetParent(parent, false); obj.transform.localPosition = local;
            Vector3 world = obj.transform.position;
            if (Physics.Raycast(world + Vector3.up * 5, Vector3.down, out var hit, 20, ~0, QueryTriggerInteraction.Ignore))
                obj.transform.position = hit.point; // sit on the floor
            Vector3 toCenter = Vector3.ProjectOnPlane(parent.position - obj.transform.position, Vector3.up);
            if (toCenter.sqrMagnitude > 0.01f) obj.transform.rotation = Quaternion.LookRotation(toCenter);
            var point = obj.AddComponent<EncounterSpawnPoint>(); point.telegraphMaterial = material;
            return point;
        }

        internal static GameObject Barrier(Transform parent, string name, Vector3 local, Material material)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube); obj.name = name;
            obj.transform.SetParent(parent, false); obj.transform.localPosition = local; obj.transform.localScale = new Vector3(1, 3, 6);
            if (material != null) obj.GetComponent<Renderer>().sharedMaterial = material;
            var obstacle = obj.AddComponent<NavMeshObstacle>(); obstacle.carving = true; obstacle.shape = NavMeshObstacleShape.Box;
            obj.SetActive(false); // closed only while the encounter runs; inactive objects are not baked into the NavMesh
            return obj;
        }

        internal static EncounterSpawn Spawn(EnemyType type, EncounterSpawnPoint point, float delay) =>
            new EncounterSpawn { type = type, point = point, delay = delay };

        private static EncounterWave Wave(string name, float delayBefore, int advanceWhenRemaining, params EncounterSpawn[] spawns)
        {
            var wave = new EncounterWave { name = name, delayBeforeWave = delayBefore, advanceWhenRemaining = advanceWhenRemaining };
            wave.spawns.AddRange(spawns);
            return wave;
        }
    }
}
