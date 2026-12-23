using System.Collections.Generic;
using Jimmy.Combat;
using Jimmy.Movement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Jimmy.Facility.Editor
{
    // Instantiates a FacilityPlan as prefab instances under one root.
    public static class FacilityAssembler
    {
        public static GameObject Instantiate(FacilityKit kit, FacilityPlan plan, string name, Vector3 origin)
        {
            var root = new GameObject(name);
            root.transform.position = origin;
            var groups = new Dictionary<string, Transform>();
            foreach (var m in plan.modules)
            {
                var prefab = kit[m.kind];
                if (prefab == null) { Debug.LogWarning($"Facility Kit has no prefab for {m.kind}."); continue; }
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, Group(root.transform, m.group, groups));
                instance.transform.localPosition = m.position;
                instance.transform.localRotation = Quaternion.Euler(0, m.yaw, 0);
            }
            if (plan.lights.Count > 0)
            {
                var parent = Group(root.transform, "Lights", groups);
                foreach (var position in plan.lights)
                {
                    var light = new GameObject("Ceiling Light").AddComponent<UnityEngine.Light>();
                    light.transform.SetParent(parent, false);
                    light.transform.localPosition = position;
                    light.type = UnityEngine.LightType.Point;
                    light.color = new Color(0.92f, 0.97f, 1f);
                    light.intensity = 2.2f;
                    light.range = 10f;
                    light.shadows = LightShadows.None;
                }
            }
            return root;
        }

        private static Transform Group(Transform root, string path, Dictionary<string, Transform> cache)
        {
            if (string.IsNullOrEmpty(path)) return root;
            if (cache.TryGetValue(path, out var found)) return found;
            int slash = path.LastIndexOf('/');
            var parent = slash < 0 ? root : Group(root, path.Substring(0, slash), cache);
            var group = new GameObject(slash < 0 ? path : path.Substring(slash + 1)).transform;
            group.SetParent(parent, false);
            // One wall identity per edge: wall-run continues across module seams along the same edge
            // and the "each wall once per airtime" rule applies to the whole edge.
            if (path.StartsWith("Walls/")) group.gameObject.AddComponent<WallSurface>();
            cache[path] = group;
            return group;
        }
    }

    public static class FacilityRoomBuilder
    {
        private const string PlayerPrefab = "Assets/MovementGym/Prefabs/GymPlayer.prefab";

        [MenuItem("Jimmy/Environment/Create Test Facility Room 16x16m", false, 20)]
        public static void CreateTestRoom()
        {
            var options = new FacilityRoomOptions();
            Focus(BuildRoom(options, FacilityGridTools.CenteredOrigin(options.cellsX * 4f, options.cellsZ * 4f)));
        }

        [MenuItem("Jimmy/Environment/Create Test Corridor 4x16m", false, 21)]
        public static void CreateTestCorridor()
        {
            var options = new FacilityCorridorOptions();
            Focus(BuildCorridor(options, FacilityGridTools.CenteredOrigin(options.lengthCells * 4f, 4f)));
        }

        private const string DefaultCombatTuning = "Assets/CombatGym/Settings/Default combat.asset";
        private const string DefaultTimeSettings = "Assets/CombatGym/Settings/Contextual time.asset";

        // Weapons need scene services: CombatEffects draws tracers / impacts / explosions, TimeDirector owns hit-stop
        // and slow motion. MovementGym and Relay Breach have them; scenes built from the kit must add them too.
        [MenuItem("Jimmy/Environment/Add Combat Services To Open Scene", false, 41)]
        public static void AddCombatServicesToOpenScene()
        {
            var scene = SceneManager.GetActiveScene();
            var added = EnsureCombatServices(scene);
            if (added == null) { Debug.Log($"{scene.name} already has CombatEffects and TimeDirector."); return; }
            EditorSceneManager.MarkSceneDirty(scene);
            if (!string.IsNullOrEmpty(scene.path)) EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = added;
            Debug.Log($"Added combat services (CombatEffects + TimeDirector) to {scene.name}.", added);
        }

        public static GameObject EnsureCombatServices(Scene scene)
        {
            bool hasEffects = false, hasTime = false;
            foreach (var root in scene.GetRootGameObjects())
            {
                hasEffects |= root.GetComponentInChildren<CombatEffects>(true) != null;
                hasTime |= root.GetComponentInChildren<TimeDirector>(true) != null;
            }
            if (hasEffects && hasTime) return null;
            // Use the player's own tuning so tracer / impact materials match its loadout.
            CombatTuning tuning = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                var combat = root.GetComponentInChildren<PlayerCombat>(true);
                if (combat != null && combat.tuning != null) { tuning = combat.tuning; break; }
            }
            if (tuning == null) tuning = AssetDatabase.LoadAssetAtPath<CombatTuning>(DefaultCombatTuning);
            var services = new GameObject("Combat Services");
            SceneManager.MoveGameObjectToScene(services, scene);
            Undo.RegisterCreatedObjectUndo(services, "Add combat services");
            if (!hasEffects) services.AddComponent<CombatEffects>().settings = tuning;
            if (!hasTime) services.AddComponent<TimeDirector>().settings = AssetDatabase.LoadAssetAtPath<TimeSettings>(DefaultTimeSettings);
            return services;
        }

        [MenuItem("Jimmy/Environment/Open Facility Showcase Scene", false, 40)]
        public static void OpenShowcase()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(FacilityPaths.ShowcaseScene) != null)
            {
                EditorSceneManager.OpenScene(FacilityPaths.ShowcaseScene);
                Debug.Log("Facility showcase already exists; preserving scene edits.");
                return;
            }
            CreateShowcase();
        }

        public static GameObject BuildRoom(FacilityRoomOptions options, Vector3 origin)
        {
            var kit = FacilityKitBuilder.EnsureKit(false);
            var plan = FacilityLayout.PlanRoom(options);
            var root = FacilityAssembler.Instantiate(kit, plan, $"Facility Room {plan.size.x:0}x{plan.size.z:0}m", origin);
            Undo.RegisterCreatedObjectUndo(root, "Create facility room");
            return root;
        }

        public static GameObject BuildCorridor(FacilityCorridorOptions options, Vector3 origin)
        {
            var kit = FacilityKitBuilder.EnsureKit(false);
            var plan = FacilityLayout.PlanCorridor(options);
            var root = FacilityAssembler.Instantiate(kit, plan, $"Facility Corridor {plan.size.x:0}m", origin);
            Undo.RegisterCreatedObjectUndo(root, "Create facility corridor");
            return root;
        }

        private static void Focus(GameObject root)
        {
            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(root.scene);
            if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        }

        // Room 16x16 at the origin, wall-run corridor from its east door, kit line-up behind the south door.
        public static Scene CreateShowcase()
        {
            var kit = FacilityKitBuilder.EnsureKit(false);
            FacilityPaths.EnsureFolder(FacilityPaths.Scenes);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var sun = new GameObject("Sun").AddComponent<UnityEngine.Light>();
            sun.type = UnityEngine.LightType.Directional;
            sun.color = new Color(1f, 0.97f, 0.92f);
            sun.intensity = 1.1f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(52, -35, 0);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.68f, 0.76f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.46f, 0.52f);
            RenderSettings.ambientGroundColor = new Color(0.18f, 0.19f, 0.21f);

            FacilityAssembler.Instantiate(kit, FacilityLayout.PlanRoom(new FacilityRoomOptions()), "Facility Test Room 16x16m", Vector3.zero);
            // East door of the default room spans z 4..8 at x = 16.
            FacilityAssembler.Instantiate(kit, FacilityLayout.PlanCorridor(new FacilityCorridorOptions { startColumns = false }),
                "Facility Corridor 16m (wall-run)", new Vector3(16, 0, 4));
            Lineup(kit);

            var volume = new GameObject("Global Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = ShowcaseProfile();

            Camera camera;
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab);
            if (playerPrefab != null)
            {
                var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
                player.name = "Player";
                player.transform.SetPositionAndRotation(new Vector3(6, 0.15f, -5), Quaternion.identity);
                var view = player.GetComponent<FpsInputView>();
                if (view != null)
                {
                    view.spawnPosition = player.transform.position;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(view);
                }
                camera = player.GetComponentInChildren<Camera>(true);
            }
            else
            {
                camera = new GameObject("Showcase Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
                camera.tag = "MainCamera";
                camera.transform.position = new Vector3(-8, 10, -16);
                camera.transform.LookAt(new Vector3(12, 1, 6));
            }
            if (camera != null)
            {
                var data = camera.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                if (PrefabUtility.IsPartOfPrefabInstance(data)) PrefabUtility.RecordPrefabInstancePropertyModifications(data);
            }

            EnsureCombatServices(scene);
            FacilityExplosionTest.Add(scene);
            EditorSceneManager.SaveScene(scene, FacilityPaths.ShowcaseScene);
            AssetDatabase.SaveAssets();
            Debug.Log("FACILITY_SHOWCASE_CREATED " + FacilityPaths.ShowcaseScene);
            return scene;
        }

        private static void Lineup(FacilityKit kit)
        {
            var root = new GameObject("Kit Line-up").transform;
            const float z = -12f;
            float cursor = 0f;
            foreach (var spec in FacilityModules.All)
            {
                var prefab = kit[spec.kind];
                if (prefab == null) continue;
                float lift = spec.kind == FacilityModuleKind.Floor ? 0.3f : spec.kind == FacilityModuleKind.Platform ? 0.8f : 0f;
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
                instance.transform.localPosition = new Vector3(cursor - spec.envelope.min.x, lift, z);
                var label = new GameObject(spec.name).AddComponent<TextMesh>();
                label.transform.SetParent(root, false);
                label.transform.localPosition = new Vector3(cursor + spec.envelope.size.x * 0.5f, 4.7f, z + 0.3f);
                label.transform.localRotation = Quaternion.Euler(0, 180, 0);   // readable from the room side
                label.text = spec.name;
                label.characterSize = 0.08f;
                label.fontSize = 48;
                label.anchor = TextAnchor.MiddleCenter;
                label.alignment = TextAlignment.Center;
                cursor += spec.envelope.size.x + 2f;
            }
            // Walkable apron between the line-up and the room's south door.
            var floor = kit[FacilityModuleKind.Floor];
            if (floor == null) return;
            var ground = new GameObject("Apron").transform;
            ground.SetParent(root, false);
            int cells = Mathf.CeilToInt(cursor / FacilityModules.Cell);
            for (int i = 0; i < cells; i++)
                for (int j = -4; j < 0; j++)
                {
                    var tile = (GameObject)PrefabUtility.InstantiatePrefab(floor, ground);
                    tile.transform.localPosition = new Vector3(i * FacilityModules.Cell, 0, j * FacilityModules.Cell);
                }
        }

        private static VolumeProfile ShowcaseProfile()
        {
            FacilityPaths.EnsureFolder(FacilityPaths.Settings);
            string path = FacilityPaths.Settings + "/VP_FacilityShowcase.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile != null) return profile;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var bloom = AddOverride<Bloom>(profile);
            bloom.threshold.Override(1f);
            bloom.intensity.Override(0.8f);
            bloom.scatter.Override(0.65f);
            AddOverride<Tonemapping>(profile).mode.Override(TonemappingMode.ACES);
            AddOverride<Vignette>(profile).intensity.Override(0.18f);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static T AddOverride<T>(VolumeProfile profile) where T : VolumeComponent
        {
            var component = profile.Add<T>(true);
            component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }
    }
}
