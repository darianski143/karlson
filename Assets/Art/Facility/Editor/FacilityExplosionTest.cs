using Jimmy.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Jimmy.Facility.Editor
{
    // Explosion playground on the showcase apron: grenade launcher pickup, a barrel by the kit window,
    // a three-barrel chain and a barrel surrounded by loose crates.
    public static class FacilityExplosionTest
    {
        public const string RootName = "Explosion Test";
        public const string BarrelPrefab = "Assets/Art/Facility/Prefabs/Props/Explosive_Barrel.prefab";
        private const string Combat = "Assets/CombatGym/Settings/";

        [MenuItem("Jimmy/Environment/Add Explosion Test To Showcase", false, 42)]
        public static void AddToShowcase()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != FacilityPaths.ShowcaseScene)
            {
                if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(FacilityPaths.ShowcaseScene);
            }
            var root = Add(scene);
            if (root == null) { Debug.Log("The showcase already has an Explosion Test area; delete it first to rebuild it."); return; }
            EditorSceneManager.SaveScene(scene);
            Debug.Log("EXPLOSION_TEST_READY", root);
        }

        public static GameObject Add(Scene scene)
        {
            foreach (var existing in scene.GetRootGameObjects()) if (existing.name == RootName) return null;
            var palette = FacilityPalette.Ensure(false);
            var barrel = EnsureBarrel(palette);
            var root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            var t = root.transform;

            Barrel(barrel, t, "Window barrel", new Vector3(8f, 0f, -9.8f));
            for (int i = 0; i < 3; i++) Barrel(barrel, t, "Chain barrel " + (i + 1), new Vector3(20f + i * 3f, 0f, -4f));
            Barrel(barrel, t, "Crate barrel", new Vector3(35f, 0f, -5f));
            for (int i = 0; i < 8; i++)
            {
                float a = i % 4 * 90f + 45f;
                var at = new Vector3(35f, 0.36f + i / 4 * 0.71f, -5f) + Quaternion.Euler(0, a, 0) * Vector3.forward * 1.7f;
                Crate(t, "Crate " + (i + 1), at, Quaternion.Euler(0, a + i * 7f, 0), palette[(int)(i % 3 == 0 ? FacilitySlot.White : FacilitySlot.Dark)]);
            }
            Launcher(t, new Vector3(8.13f, 0.34f, -3.24f), palette);
            return root;
        }

        private static void Barrel(GameObject prefab, Transform parent, string name, Vector3 position)
        {
            var barrel = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            barrel.name = name; barrel.transform.localPosition = position + Vector3.up * 0.6f;
        }

        private static void Crate(Transform parent, string name, Vector3 position, Quaternion rotation, Material material)
        {
            var crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crate.name = name; crate.transform.SetParent(parent, false);
            crate.transform.SetLocalPositionAndRotation(position, rotation); crate.transform.localScale = Vector3.one * 0.7f;
            crate.GetComponent<Renderer>().sharedMaterial = material;
            crate.AddComponent<Rigidbody>().mass = 3f; crate.AddComponent<PhysicsImpulseBody>();
        }

        // The launcher has no model yet: a simple tube and stock, picked up and held like every other weapon.
        private static void Launcher(Transform parent, Vector3 position, Material[] palette)
        {
            var definition = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(Combat + "Grenade launcher.asset");
            if (definition == null) return;
            var pickup = new GameObject("Grenade launcher pickup");
            pickup.transform.SetParent(parent, false);
            pickup.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(0, -90, 0));
            pickup.AddComponent<BoxCollider>().size = definition.bodySize;
            Piece(pickup.transform, PrimitiveType.Cylinder, "Tube", new Vector3(0, 0.06f, 0.1f), new Vector3(0.13f, 0.2f, 0.13f), Quaternion.Euler(90, 0, 0), palette[(int)FacilitySlot.Dark]);
            Piece(pickup.transform, PrimitiveType.Cylinder, "Ring", new Vector3(0, 0.06f, 0.27f), new Vector3(0.145f, 0.012f, 0.145f), Quaternion.Euler(90, 0, 0), palette[(int)FacilitySlot.Orange]);
            Piece(pickup.transform, PrimitiveType.Cube, "Body", new Vector3(0, 0.03f, -0.13f), new Vector3(0.1f, 0.15f, 0.28f), Quaternion.identity, palette[(int)FacilitySlot.White]);
            Piece(pickup.transform, PrimitiveType.Cube, "Grip", new Vector3(0, -0.12f, -0.18f), new Vector3(0.055f, 0.19f, 0.08f), Quaternion.Euler(15, 0, 0), palette[(int)FacilitySlot.Dark]);
            pickup.AddComponent<WeaponPickup>().weapon = definition;
        }

        private static GameObject EnsureBarrel(Material[] palette)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(BarrelPrefab);
            if (existing != null) return existing;
            FacilityPaths.EnsureFolder("Assets/Art/Facility/Prefabs/Props");
            var root = new GameObject("Explosive_Barrel");
            try
            {
                var box = root.AddComponent<CapsuleCollider>(); box.height = 1.2f; box.radius = 0.4f;
                Piece(root.transform, PrimitiveType.Cylinder, "Body", Vector3.zero, new Vector3(0.76f, 0.58f, 0.76f), Quaternion.identity, palette[(int)FacilitySlot.Dark]);
                foreach (float y in new[] { -0.57f, 0.57f })
                    Piece(root.transform, PrimitiveType.Cylinder, "Rim", new Vector3(0, y, 0), new Vector3(0.82f, 0.03f, 0.82f), Quaternion.identity, palette[(int)FacilitySlot.White]);
                foreach (float y in new[] { -0.2f, 0.2f })
                    Piece(root.transform, PrimitiveType.Cylinder, "Band", new Vector3(0, y, 0), new Vector3(0.79f, 0.035f, 0.79f), Quaternion.identity, palette[(int)FacilitySlot.Orange]);
                var barrel = root.AddComponent<ExplosiveBarrel>();
                barrel.durability = AssetDatabase.LoadAssetAtPath<HealthSettings>(Combat + "Barrel health.asset");
                barrel.explosion = AssetDatabase.LoadAssetAtPath<ExplosionSettings>(Combat + "Barrel explosion.asset");
                return PrefabUtility.SaveAsPrefabAsset(root, BarrelPrefab);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static void Piece(Transform parent, PrimitiveType type, string name, Vector3 position, Vector3 scale, Quaternion rotation, Material material)
        {
            var piece = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(piece.GetComponent<Collider>());
            piece.name = name; piece.transform.SetParent(parent, false);
            piece.transform.SetLocalPositionAndRotation(position, rotation); piece.transform.localScale = scale;
            piece.GetComponent<Renderer>().sharedMaterial = material;
        }
    }
}
