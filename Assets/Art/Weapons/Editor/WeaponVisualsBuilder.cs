using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jimmy.Combat;
using Jimmy.Facility.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Jimmy.Weapons.Editor
{
    // Builds Weapon_Pistol / Weapon_Rifle (from the .blend models) and Weapon_Shotgun (procedural) and wires them into
    // the existing WeaponDefinitions: viewModelPrefab, bodySize (= BoxCollider), triggerGuardPivot (= GripPoint),
    // viewModelOffset. Gameplay values of existing definitions are never touched.
    public static class WeaponVisualsBuilder
    {
        [MenuItem("Jimmy/Weapons/Build Weapon Visuals (missing)", false, 0)]
        public static void BuildMissing() => Build(false);

        [MenuItem("Jimmy/Weapons/Rebuild Weapon Visuals (overwrite)", false, 1)]
        public static void Rebuild()
        {
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog("Rebuild weapon visuals",
                "Regenerate Weapon_Pistol, Weapon_Rifle and Weapon_Shotgun from the models / shotgun design? " +
                "GUIDs are kept; manual edits to these prefabs are lost.", "Rebuild", "Cancel")) return;
            Build(true);
        }

        public static void Build(bool rebuild)
        {
            FacilityPaths.EnsureFolder(WeaponVisualSpecs.PrefabFolder);
            FacilityPaths.EnsureFolder(WeaponVisualSpecs.MeshFolder);
            var palette = FacilityPalette.Ensure(false);
            var built = new List<string>();
            foreach (var spec in WeaponVisualSpecs.All)
            {
                var prefab = Prefab(spec, palette, rebuild);
                if (prefab == null) continue;
                WeaponActionParts.Ensure(spec, $"{WeaponVisualSpecs.PrefabFolder}/{spec.prefabName}.prefab", palette);
                var definition = Definition(spec);
                if (definition == null) continue;
                Wire(definition, prefab, spec);
                built.Add($"{spec.prefabName} -> {definition.name}");
            }
            WeaponFirePresets.EnsureAll(false);
            AddToLoadouts(AssetDatabase.LoadAssetAtPath<WeaponDefinition>(WeaponVisualSpecs.Rifle.definitionPath));
            AssetDatabase.SaveAssets();
            Debug.Log("WEAPON_VISUALS_READY " + string.Join(", ", built));
        }

        // ---------- prefabs ----------

        private static GameObject Prefab(WeaponVisualSpec spec, Material[] palette, bool rebuild)
        {
            string path = $"{WeaponVisualSpecs.PrefabFolder}/{spec.prefabName}.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            string desired = DesiredSource(spec);
            if (existing != null && !rebuild)
            {
                string current = CurrentSource(existing);
                // Unknown = built before source tracking from the same model: keep it.
                if (desired == null || current == desired || current == DesiredSourceUnknown) return existing;
                Debug.Log($"{spec.prefabName}: source changed ({current} -> {desired}); regenerating the prefab.", existing);
            }

            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject(spec.prefabName);
                SceneManager.MoveGameObjectToScene(root, preview);
                Vector3 size = Vector3.zero, muzzle = Vector3.zero, eject = Vector3.zero, grip = Vector3.zero;
                string used = ProceduralSource;
                bool ok = desired != ProceduralSource &&
                    BuildImported(spec, root.transform, palette, preview, out size, out muzzle, out eject, out grip, out used);
                if (!ok && spec.proceduralFallback)
                {
                    for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
                    if (desired != ProceduralSource) Debug.LogWarning($"{spec.prefabName}: model import failed; using the procedural placeholder.");
                    ok = BuildShotgun(root.transform, palette, out size, out muzzle, out eject, out grip);
                    used = ProceduralSource;
                }
                if (!ok) return existing;

                var box = root.AddComponent<BoxCollider>();      // physical box (thrown / world pickup); centred like PhysicalWeapon expects
                box.center = Vector3.zero;
                box.size = size;
                var sockets = root.AddComponent<WeaponSockets>();
                sockets.sourceModel = used;
                sockets.muzzle = Socket(root.transform, "MuzzlePoint", muzzle, Quaternion.identity);
                sockets.eject = Socket(root.transform, "EjectPoint", eject, Quaternion.LookRotation(Vector3.right, Vector3.up));
                sockets.grip = Socket(root.transform, "GripPoint", grip, Quaternion.identity);
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
        }

        private const string ProceduralSource = "procedural";

        // First model file present on disk, else "procedural" when the spec allows it, else null (nothing to build from).
        private static string DesiredSource(WeaponVisualSpec spec)
        {
            if (spec.modelPaths != null)
                foreach (var candidate in spec.modelPaths)
                    if (File.Exists(FacilityPaths.Absolute(candidate))) return candidate;
            return spec.proceduralFallback ? ProceduralSource : null;
        }

        private static string CurrentSource(GameObject prefab)
        {
            var sockets = prefab.GetComponent<WeaponSockets>();
            if (sockets != null && !string.IsNullOrEmpty(sockets.sourceModel)) return sockets.sourceModel;
            // Prefabs from the first builder version: the procedural shotgun is recognisable by its mesh.
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh != null && filter.sharedMesh.name == "SM_Weapon_Shotgun") return ProceduralSource;
            return DesiredSourceUnknown;
        }

        private const string DesiredSourceUnknown = "unknown";

        private static Transform Socket(Transform root, string name, Vector3 position, Quaternion rotation)
        {
            var t = new GameObject(name).transform;
            t.SetParent(root, false);
            t.SetLocalPositionAndRotation(position, rotation);
            return t;
        }

        private static bool BuildShotgun(Transform root, Material[] palette, out Vector3 size, out Vector3 muzzle, out Vector3 eject, out Vector3 grip)
        {
            var all = WeaponMeshBuilder.Build("bounds", ShotgunDesign.Parts(), out _);
            var bounds = all.bounds;
            Object.DestroyImmediate(all);
            var mesh = SaveMesh(WeaponMeshBuilder.Build("SM_Weapon_Shotgun", ShotgunDesign.Parts().Where(p => p.name != "Pump").ToList(), out var slots));
            var model = new GameObject("Model");
            model.transform.SetParent(root, false);
            model.transform.localPosition = -bounds.center;
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = model.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = slots.Select(s => palette[(int)s]).ToArray();
            renderer.shadowCastingMode = ShadowCastingMode.On;
            AddShotgunPump(model.transform, palette);
            size = bounds.size;
            muzzle = ShotgunDesign.Muzzle - bounds.center;
            eject = ShotgunDesign.Eject - bounds.center;
            grip = ShotgunDesign.Grip - bounds.center;
            return true;
        }

        // The pump is its own object so the fire animation can rack it.
        internal static void AddShotgunPump(Transform model, Material[] palette)
        {
            var mesh = SaveMesh(WeaponMeshBuilder.Build("SM_Weapon_Shotgun_Pump", ShotgunDesign.Parts().Where(p => p.name == "Pump").ToList(), out var slots));
            var pump = new GameObject("Pump");
            pump.transform.SetParent(model, false);
            pump.AddComponent<MeshFilter>().sharedMesh = mesh;
            pump.AddComponent<MeshRenderer>().sharedMaterials = slots.Select(s => palette[(int)s]).ToArray();
        }

        internal static void RebuildShotgunBody() =>
            SaveMesh(WeaponMeshBuilder.Build("SM_Weapon_Shotgun", ShotgunDesign.Parts().Where(p => p.name != "Pump").ToList(), out _));

        private static bool BuildImported(WeaponVisualSpec spec, Transform root, Material[] palette, Scene preview,
            out Vector3 size, out Vector3 muzzle, out Vector3 eject, out Vector3 grip, out string used)
        {
            size = muzzle = eject = grip = Vector3.zero;
            GameObject model = null; used = null;
            foreach (var candidate in spec.modelPaths)
            {
                if (!File.Exists(FacilityPaths.Absolute(candidate))) continue;
                ConfigureImporter(candidate);
                model = AssetDatabase.LoadAssetAtPath<GameObject>(candidate);
                if (model != null) { used = candidate; break; }
            }
            if (model == null)
            {
                Debug.LogError($"{spec.prefabName}: no importable model among {string.Join(", ", spec.modelPaths)}. " +
                    "Unity imports .blend files only when Blender is installed (it converts them to FBX in the background). " +
                    "Install Blender or export the model from Blender as FBX next to the .blend, then run Jimmy > Weapons > Build Weapon Visuals again.");
                return false;
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, preview);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            instance.name = "Model";
            foreach (var c in instance.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c.gameObject);
            foreach (var l in instance.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l.gameObject);
            foreach (var c in instance.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            instance.transform.SetParent(root, false);
            instance.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            instance.transform.localScale = Vector3.one;

            var points = Points(instance.transform, instance.transform);
            if (points.Count == 0) { Debug.LogError($"{spec.prefabName}: {used} has no mesh vertices."); return false; }
            Vector3? hint = null;
            var hintTransform = string.IsNullOrEmpty(spec.muzzleHint) ? null : Find(instance.transform, spec.muzzleHint);
            if (hintTransform != null)
            {
                var hintPoints = Points(hintTransform, instance.transform);
                if (hintPoints.Count > 0) hint = Average(hintPoints);
            }
            var fit = WeaponModelFitter.Fit(points, spec.length, hint);
            // Explicit empties from the .blend win over the measured fallbacks; read them before re-posing the model.
            var explicitMuzzle = ExplicitSocket(instance.transform, "MuzzlePoint", fit);
            var explicitEject = ExplicitSocket(instance.transform, "EjectPoint", fit);
            var explicitGrip = ExplicitSocket(instance.transform, "GripPoint", fit);

            instance.transform.localRotation = fit.rotation;
            instance.transform.localScale = Vector3.one * fit.scale;
            instance.transform.localPosition = -(fit.rotation * (fit.center * fit.scale));

            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = palette[(int)Slot(spec, materials[i])];
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = ShadowCastingMode.On;
            }

            var half = fit.HalfExtents;
            size = fit.size;
            muzzle = explicitMuzzle ?? (spec.muzzleFromGeometry ? fit.frontCenter : Vector3.Scale(spec.muzzle, half));
            eject = explicitEject ?? Vector3.Scale(spec.eject, half);
            grip = explicitGrip ?? Vector3.Scale(spec.grip, half);
            Debug.Log($"{spec.prefabName}: fitted {used} -> size {size.ToString("F3")} m (scale {fit.scale:F4}).");
            return true;
        }

        private static void ConfigureImporter(string path)
        {
            if (!(AssetImporter.GetAtPath(path) is ModelImporter importer)) return;
            bool changed = false;
            if (importer.importCameras) { importer.importCameras = false; changed = true; }
            if (importer.importLights) { importer.importLights = false; changed = true; }
            if (!importer.isReadable) { importer.isReadable = true; changed = true; }   // vertices are measured to fit the model
            if (importer.addCollider) { importer.addCollider = false; changed = true; }
            if (changed) importer.SaveAndReimport();
        }

        private static FacilitySlot Slot(WeaponVisualSpec spec, Material material)
        {
            if (material == null) return FacilitySlot.Dark;
            foreach (var pair in spec.materials)
                if (string.Equals(material.name, pair.Key, System.StringComparison.OrdinalIgnoreCase)) return pair.Value;
            // Unknown material: classify by colour (blue/cyan or emissive -> cyan, light -> white, else dark).
            Color c = material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : material.HasProperty("_Color") ? material.color : Color.grey;
            Color.RGBToHSV(c, out float h, out float s, out float v);
            if (s > 0.45f && v > 0.35f && h > 0.45f && h < 0.7f) return FacilitySlot.Cyan;
            if (material.IsKeywordEnabled("_EMISSION")) return FacilitySlot.Cyan;
            return v > 0.5f ? FacilitySlot.White : FacilitySlot.Dark;
        }

        private static List<Vector3> Points(Transform from, Transform space)
        {
            var points = new List<Vector3>();
            foreach (var filter in from.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                var m = space.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                foreach (var v in mesh.vertices) points.Add(m.MultiplyPoint3x4(v));
            }
            return points;
        }

        private static Vector3 Average(List<Vector3> points)
        {
            var sum = Vector3.zero;
            foreach (var p in points) sum += p;
            return sum / points.Count;
        }

        private static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (string.Equals(t.name, name, System.StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }

        private static Vector3? ExplicitSocket(Transform model, string name, WeaponFit fit)
        {
            var t = Find(model, name);
            if (t == null) return null;
            return fit.Apply(model.InverseTransformPoint(t.position));
        }

        internal static Mesh SaveMesh(Mesh mesh)
        {
            string path = $"{WeaponVisualSpecs.MeshFolder}/{mesh.name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            string name = existing.name;
            EditorUtility.CopySerialized(mesh, existing);
            existing.name = name;
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(mesh);
            return existing;
        }

        // ---------- definitions ----------

        private static WeaponDefinition Definition(WeaponVisualSpec spec)
        {
            var definition = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(spec.definitionPath);
            if (definition != null) return definition;
            if (spec.initializeNewDefinition == null)
            {
                Debug.LogWarning($"{spec.prefabName}: {spec.definitionPath} not found; prefab built but not wired.");
                return null;
            }
            var template = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(WeaponVisualSpecs.Pistol.definitionPath);
            definition = template != null ? Object.Instantiate(template) : ScriptableObject.CreateInstance<WeaponDefinition>();
            definition.name = Path.GetFileNameWithoutExtension(spec.definitionPath);
            definition.viewModelPrefab = null;          // the clone must not inherit the pistol's model
            definition.chamberClip = template != null ? template.chamberClip : null;
            spec.initializeNewDefinition(definition);
            AssetDatabase.CreateAsset(definition, spec.definitionPath);
            Debug.Log($"Created {spec.definitionPath} (automatic, {definition.magazineCapacity} rounds).", definition);
            return definition;
        }

        // Visual fields only; a definition pointing at a different, hand-assigned prefab is left alone.
        private static void Wire(WeaponDefinition definition, GameObject prefab, WeaponVisualSpec spec)
        {
            if (definition.viewModelPrefab != null && definition.viewModelPrefab != prefab)
            {
                Debug.LogWarning($"{definition.name} already uses {definition.viewModelPrefab.name}; not replaced.", definition);
                return;
            }
            var box = prefab.GetComponent<BoxCollider>();
            var sockets = prefab.GetComponent<WeaponSockets>();
            definition.viewModelPrefab = prefab;
            if (box != null) definition.bodySize = box.size;
            if (sockets != null && sockets.grip != null) definition.triggerGuardPivot = sockets.grip.localPosition;
            if (definition.viewModelOffset == Vector3.zero) definition.viewModelOffset = spec.viewModelOffset;   // keep hand tuning
            EditorUtility.SetDirty(definition);
        }

        // Pickups only work for weapons listed in the player's CombatTuning; append the rifle wherever the pistol is.
        private static void AddToLoadouts(WeaponDefinition rifle)
        {
            if (rifle == null) return;
            var pistol = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(WeaponVisualSpecs.Pistol.definitionPath);
            foreach (var guid in AssetDatabase.FindAssets("t:CombatTuning"))
            {
                var tuning = AssetDatabase.LoadAssetAtPath<CombatTuning>(AssetDatabase.GUIDToAssetPath(guid));
                if (tuning == null || tuning.weapons == null || !tuning.weapons.Contains(pistol) || tuning.weapons.Contains(rifle)) continue;
                tuning.weapons = tuning.weapons.Concat(new[] { rifle }).ToArray();
                EditorUtility.SetDirty(tuning);
                Debug.Log($"Added Rifle to {tuning.name} (slot {tuning.weapons.Length}, key {tuning.weapons.Length}).", tuning);
            }
        }

        // ---------- scene helpers ----------

        [MenuItem("Jimmy/Weapons/Add Weapon Pickups At Scene Pivot", false, 20)]
        public static void AddPickups()
        {
            var pivot = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
            var right = SceneView.lastActiveSceneView != null ? Vector3.ProjectOnPlane(SceneView.lastActiveSceneView.rotation * Vector3.right, Vector3.up).normalized : Vector3.right;
            if (right.sqrMagnitude < 0.5f) right = Vector3.right;
            int i = 0; GameObject last = null;
            foreach (var spec in WeaponVisualSpecs.All)
            {
                var definition = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(spec.definitionPath);
                if (definition == null || definition.viewModelPrefab == null) { Debug.LogWarning($"Build weapon visuals first ({spec.prefabName})."); continue; }
                last = CreatePickup(definition, pivot + right * ((i++ - 1) * 1.2f) + Vector3.up * 1f, Quaternion.LookRotation(-right), null);
            }
            if (last != null) Selection.activeGameObject = last;
        }

        [MenuItem("Jimmy/Weapons/Replace Scene Weapon Pickups With Models", false, 21)]
        public static void ReplaceScenePickups()
        {
            int replaced = 0;
            foreach (var pickup in Object.FindObjectsByType<WeaponPickup>(FindObjectsInactive.Include))
            {
                if (pickup.weapon == null || pickup.weapon.viewModelPrefab == null || pickup.GetComponent<WeaponSockets>() != null) continue;
                if (EditorUtility.IsPersistent(pickup)) continue;
                var old = pickup.gameObject;
                CreatePickup(pickup.weapon, old.transform.position, old.transform.rotation, old.transform.parent, old.name);
                Undo.DestroyObjectImmediate(old);
                replaced++;
            }
            Debug.Log($"Replaced {replaced} greybox weapon pickup(s) with model prefabs. Save the scene to keep the change.");
        }

        // The rifle is in the Movement Gym loadout, so the gym needs a pickup for it (next to the shotgun pickup).
        [MenuItem("Jimmy/Weapons/Add Rifle Pickup To Movement Gym", false, 22)]
        public static void AddGymRiflePickup()
        {
            const string gym = "Assets/MovementGym/Scenes/MovementGym.unity";
            var rifle = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(WeaponVisualSpecs.Rifle.definitionPath);
            if (rifle == null || rifle.viewModelPrefab == null) { Debug.LogWarning("Build weapon visuals first (Rifle)."); return; }
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(gym);
            var pickups = Object.FindObjectsByType<WeaponPickup>(FindObjectsInactive.Include);
            if (pickups.Any(p => p.weapon == rifle)) { Debug.Log("Movement Gym already has a Rifle pickup."); return; }
            var shotgun = pickups.FirstOrDefault(p => p.weapon != null && p.weapon.kind == WeaponKind.Shotgun);
            var position = shotgun != null ? shotgun.transform.position + Vector3.right * 6f : new Vector3(94f, 0.8f, -4f);
            var created = CreatePickup(rifle, position, Quaternion.identity, shotgun != null ? shotgun.transform.parent : null, "Rifle pickup");
            EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = created;
            Debug.Log($"Rifle pickup added to Movement Gym at {position}.", created);
        }

        public static GameObject CreatePickup(WeaponDefinition definition, Vector3 position, Quaternion rotation, Transform parent, string name = null)
        {
            var scene = parent != null ? parent.gameObject.scene : SceneManager.GetActiveScene();
            var go = (GameObject)PrefabUtility.InstantiatePrefab(definition.viewModelPrefab, scene);
            if (parent != null) go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(position, rotation);
            go.name = name ?? definition.displayName + " pickup";
            Undo.RegisterCreatedObjectUndo(go, "Create weapon pickup");
            var pickup = Undo.AddComponent<WeaponPickup>(go);
            pickup.weapon = definition;
            EditorSceneManager.MarkSceneDirty(go.scene);
            return go;
        }
    }
}
