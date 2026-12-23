using System.Collections.Generic;
using Jimmy.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Jimmy.Facility.Editor
{
    public sealed class FacilityKit
    {
        private readonly Dictionary<FacilityModuleKind, GameObject> prefabs = new Dictionary<FacilityModuleKind, GameObject>();
        public Material[] Palette { get; internal set; }

        public GameObject this[FacilityModuleKind kind]
        {
            get => prefabs.TryGetValue(kind, out var prefab) ? prefab : null;
            internal set => prefabs[kind] = value;
        }
    }

    // Generates the URP palette, procedural meshes and prefabs of the Facility Kit.
    // Default = create what is missing, regenerate only prefabs older than their spec version, keep everything else.
    public static class FacilityKitBuilder
    {
        public const string GlassSettingsPath = FacilityPaths.Settings + "/DS_FacilityGlass.asset";
        private const int IgnoreRaycastLayer = 2;
        private const StaticEditorFlags StaticFlags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI |
            StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;

        [MenuItem("Jimmy/Environment/Build Facility Kit (missing assets)", false, 0)]
        public static void BuildMissing()
        {
            EnsureKit(false);
            Debug.Log("FACILITY_KIT_READY " + FacilityPaths.Prefabs);
        }

        [MenuItem("Jimmy/Environment/Rebuild Facility Kit (overwrite)", false, 1)]
        public static void Rebuild()
        {
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog("Rebuild Facility Kit",
                "Overwrite the Facility Kit materials, textures, meshes and prefabs from code? " +
                "Asset GUIDs are kept, but manual edits to these assets are lost and prefab-instance overrides may be reset.",
                "Rebuild", "Cancel")) return;
            EnsureKit(true);
            Debug.Log("FACILITY_KIT_REBUILT " + FacilityPaths.Prefabs);
        }

        public static FacilityKit EnsureKit(bool rebuild)
        {
            FacilityPaths.EnsureFolder(FacilityPaths.Meshes);
            FacilityPaths.EnsureFolder(FacilityPaths.Prefabs);
            FacilityPaths.EnsureFolder(FacilityPaths.Settings);
            EnsureTag(FacilityModules.WallRunTag);
            var kit = new FacilityKit { Palette = FacilityPalette.Ensure(rebuild) };
            foreach (var spec in FacilityModules.All) kit[spec.kind] = Prefab(spec, kit.Palette, rebuild);
            AssetDatabase.SaveAssets();
            return kit;
        }

        public static DestructibleSettings GlassSettings(bool rebuild)
        {
            var settings = AssetDatabase.LoadAssetAtPath<DestructibleSettings>(GlassSettingsPath);
            if (settings != null && !rebuild) return settings;
            bool created = settings == null;
            if (created) settings = ScriptableObject.CreateInstance<DestructibleSettings>();
            settings.health = 1f;               // any bullet or explosion
            settings.fragmentMass = 0.25f;
            settings.fragmentImpulseScale = 0.6f;
            settings.scatterSpeed = 1.2f;
            settings.fragmentLifetime = 6f;
            if (created) AssetDatabase.CreateAsset(settings, GlassSettingsPath);
            else EditorUtility.SetDirty(settings);
            return settings;
        }

        private static GameObject Prefab(FacilityModuleSpec spec, Material[] palette, bool rebuild)
        {
            string path = $"{FacilityPaths.Prefabs}/{spec.name}.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null && !rebuild)
            {
                var module = existing.GetComponent<FacilityModule>();
                int current = module != null ? module.kitVersion : 0;
                if (current >= spec.version) return existing;
                Debug.Log($"Facility Kit: upgrading {spec.name} v{current} -> v{spec.version} (prefab regenerated).", existing);
            }

            // Assemble in a preview scene so the open scene is never touched or dirtied.
            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = Node(spec.name, spec.parts, spec.colliders, palette, "SM_" + spec.name, true, out _);
                SceneManager.MoveGameObjectToScene(root, preview);
                var module = root.AddComponent<FacilityModule>();
                module.kind = spec.kind;
                module.localBounds = spec.envelope;
                module.widthCells = spec.widthCells;
                module.kitVersion = spec.version;
                GameObjectUtility.SetStaticEditorFlags(root, StaticFlags);
                try { root.tag = spec.tag; }
                catch (UnityException) { Debug.LogWarning($"Tag '{spec.tag}' is missing; {spec.name} stays Untagged."); }

                if (spec.kind == FacilityModuleKind.WallWindow) BuildGlass(root.transform, palette, rebuild, preview);
                if (spec.kind == FacilityModuleKind.Doorframe) BuildDoor(root.transform, palette, preview);
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
        }

        // Glass (static renderer + collider, Breakable) -> Shard i (inactive kinematic bodies) + Shatter Sensor (trigger).
        private static void BuildGlass(Transform root, Material[] palette, bool rebuild, Scene preview)
        {
            var glass = Node("Glass", FacilityModules.GlassParts(), new List<Bounds> { FacilityModules.GlassCollider },
                palette, "SM_Wall_4x4_Window_Glass", false, out _);
            Attach(glass, root, FacilityModules.WindowCenter, preview);
            GameObjectUtility.SetStaticEditorFlags(glass, StaticFlags & ~StaticEditorFlags.OccluderStatic);

            var breakable = glass.AddComponent<Breakable>();
            breakable.settings = GlassSettings(rebuild);
            breakable.intactRenderer = glass.GetComponent<Renderer>();
            breakable.intactCollider = glass.GetComponent<Collider>();

            var shardMesh = SaveMesh(FacilityMeshBuilder.Build("SM_Facility_GlassShard",
                new[] { new FacilityPart(new Bounds(Vector3.zero, Vector3.one), FacilitySlot.Glass) }, out _));
            var fragments = new List<Rigidbody>();
            for (int row = 0; row < FacilityModules.ShardRows; row++)
                for (int column = 0; column < FacilityModules.ShardColumns; column++)
                {
                    var cell = FacilityModules.Shard(column, row);
                    var shard = new GameObject($"Shard {fragments.Count}");
                    Attach(shard, glass.transform, cell.center, preview);
                    shard.transform.localScale = cell.size;
                    shard.AddComponent<MeshFilter>().sharedMesh = shardMesh;
                    var renderer = shard.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = palette[(int)FacilitySlot.Glass];
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    shard.AddComponent<BoxCollider>();
                    var body = shard.AddComponent<Rigidbody>();
                    body.isKinematic = true;
                    body.mass = breakable.settings.fragmentMass;
                    fragments.Add(body);
                    shard.SetActive(false);
                }
            breakable.fragments = fragments.ToArray();

            var sensorObject = new GameObject("Shatter Sensor");
            Attach(sensorObject, glass.transform, Vector3.zero, preview);
            sensorObject.layer = IgnoreRaycastLayer;
            var sensor = sensorObject.AddComponent<BoxCollider>();
            sensor.isTrigger = true;
            sensor.center = FacilityModules.GlassSensor.center;
            sensor.size = FacilityModules.GlassSensor.size;
            var impact = sensorObject.AddComponent<FacilityGlassImpact>();
            impact.breakable = breakable;
            impact.sensor = sensor;
            impact.paneSize = FacilityModules.WindowSize;
        }

        // Door (FacilityDoor + NavMeshObstacle) -> Slat 0..N-1 (kinematic, telescoping) + Status Light.
        private static void BuildDoor(Transform root, Material[] palette, Scene preview)
        {
            var doorObject = new GameObject("Door");
            Attach(doorObject, root, Vector3.zero, preview);
            var door = doorObject.AddComponent<FacilityDoor>();
            var indicators = new List<FacilityIndicator>();
            int n = FacilityModules.DoorSlatCount;
            door.slats = new Transform[n];
            door.slatTravel = new float[n];
            for (int i = 0; i < n; i++)
            {
                var slat = Node($"Slat {i}", FacilityModules.SlatParts(i), new List<Bounds> { FacilityModules.SlatCollider(i) },
                    palette, $"SM_Doorframe_Modular_Slat{i}", true, out var slots);
                Attach(slat, doorObject.transform, FacilityModules.SlatPosition(i), preview);
                var body = slat.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                door.slats[i] = slat.transform;
                door.slatTravel[i] = FacilityModules.SlatTravel(i);
                int stripe = System.Array.IndexOf(slots, FacilitySlot.Orange);
                if (stripe >= 0) indicators.Add(new FacilityIndicator { renderer = slat.GetComponent<Renderer>(), materialIndex = stripe });
            }
            var status = Node("Status Light", FacilityModules.StatusLightParts(), new List<Bounds>(), palette,
                "SM_Doorframe_Modular_StatusLight", false, out _);
            Attach(status, doorObject.transform, Vector3.zero, preview);
            indicators.Add(new FacilityIndicator { renderer = status.GetComponent<Renderer>(), materialIndex = 0 });

            // Bake the NavMesh as if the door were open; the obstacle carves it at runtime while closed/locked.
            doorObject.AddComponent<global::Unity.AI.Navigation.NavMeshModifier>().ignoreFromBuild = true;
            var obstacle = doorObject.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = FacilityModules.DoorCenter;
            obstacle.size = FacilityModules.DoorOpeningSize;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = false;   // the door itself does not move; carve as soon as it is enabled

            door.obstacle = obstacle;
            door.indicators = indicators.ToArray();
            door.lockedMaterial = palette[(int)FacilitySlot.Red];
            door.closedMaterial = palette[(int)FacilitySlot.Orange];
            door.openMaterial = palette[(int)FacilitySlot.Green];
            var c = FacilityModules.DoorCenter;
            door.zone = new Bounds(c, new Vector3(FacilityModules.DoorMaxX - FacilityModules.DoorMinX + 0.8f, FacilityModules.DoorHeight, 6f));
            door.doorway = new Bounds(c, new Vector3(FacilityModules.DoorMaxX - FacilityModules.DoorMinX, FacilityModules.DoorHeight, 0.8f));
        }

        private static void Attach(GameObject child, Transform parent, Vector3 localPosition, Scene preview)
        {
            if (child.transform.parent == null && child.scene != preview) SceneManager.MoveGameObjectToScene(child, preview);
            child.transform.SetParent(parent, false);
            child.transform.localPosition = localPosition;
        }

        private static GameObject Node(string name, List<FacilityPart> parts, List<Bounds> colliders,
            Material[] palette, string meshName, bool castShadows, out FacilitySlot[] slots)
        {
            var go = new GameObject(name);
            slots = new FacilitySlot[0];
            if (parts.Count > 0)
            {
                var mesh = SaveMesh(FacilityMeshBuilder.Build(meshName, parts, out slots));
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                var materials = new Material[slots.Length];
                for (int i = 0; i < slots.Length; i++) materials[i] = palette[(int)slots[i]];
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            foreach (var box in colliders)
            {
                var collider = go.AddComponent<BoxCollider>();
                collider.center = box.center;
                collider.size = box.size;
            }
            return go;
        }

        // Rewrites an existing mesh asset in place so prefab references and GUIDs stay valid.
        private static Mesh SaveMesh(Mesh mesh)
        {
            Unwrapping.GenerateSecondaryUVSet(mesh);
            string path = $"{FacilityPaths.Meshes}/{mesh.name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            string name = existing.name;
            EditorUtility.CopySerialized(mesh, existing);
            existing.name = name;
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(mesh);
            return existing;
        }

        public static void EnsureTag(string tag)
        {
            foreach (var t in UnityEditorInternal.InternalEditorUtility.tags) if (t == tag) return;
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0) return;
            var manager = new SerializedObject(assets[0]);
            var tags = manager.FindProperty("tags");
            for (int i = 0; i < tags.arraySize; i++)
                if (tags.GetArrayElementAtIndex(i).stringValue == tag) return;
            tags.InsertArrayElementAtIndex(tags.arraySize);
            tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
            manager.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
