using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Jimmy.Facility.Editor
{
    public static class FacilityGridTools
    {
        public static Vector3 ScenePivot()
        {
            var view = SceneView.lastActiveSceneView;
            return view != null ? view.pivot : Vector3.zero;
        }

        // Corner origin (on the 4 m grid, y = 0) that centres a footprint on the scene view pivot.
        public static Vector3 CenteredOrigin(float width, float depth)
        {
            var p = ScenePivot() - new Vector3(width, 0, depth) * 0.5f;
            var snapped = FacilityGrid.SnapPosition(p, FacilityGrid.Coarse);
            snapped.y = 0f;
            return snapped;
        }

        [MenuItem("Jimmy/Environment/Snap Selection to 2m Grid", false, 60)]
        private static void Snap2() => SnapSelection(FacilityGrid.Fine);

        [MenuItem("Jimmy/Environment/Snap Selection to 4m Grid", false, 61)]
        private static void Snap4() => SnapSelection(FacilityGrid.Coarse);

        [MenuItem("Jimmy/Environment/Rotate Selection 90 deg", false, 62)]
        private static void Rotate90() => RotateSelection(90f);

        [MenuItem("Jimmy/Environment/Snap Selection to 2m Grid", true)]
        [MenuItem("Jimmy/Environment/Snap Selection to 4m Grid", true)]
        [MenuItem("Jimmy/Environment/Rotate Selection 90 deg", true)]
        private static bool HasSelection() => Selection.transforms.Length > 0;

        public static void SnapSelection(float step)
        {
            foreach (var t in Selection.transforms)
            {
                Undo.RecordObject(t, "Snap to facility grid");
                t.position = FacilityGrid.SnapPosition(t.position, step);
                if (t.GetComponent<FacilityModule>() != null) t.rotation = FacilityGrid.SnapRotation(t.rotation);
            }
        }

        // Turns around each object's own pivot: a module pivot on a grid point stays on it.
        public static void RotateSelection(float degrees)
        {
            foreach (var t in Selection.transforms)
            {
                Undo.RecordObject(t, "Rotate facility module");
                t.rotation = Quaternion.Euler(0, degrees, 0) * t.rotation;
            }
        }

        public static GameObject PlaceModule(FacilityModuleKind kind, float step)
        {
            var prefab = FacilityKitBuilder.EnsureKit(false)[kind];
            if (prefab == null) return null;
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, SceneManager.GetActiveScene());
            instance.transform.position = FacilityGrid.SnapPosition(ScenePivot(), step, 0.5f);
            Undo.RegisterCreatedObjectUndo(instance, "Place " + prefab.name);
            Selection.activeGameObject = instance;
            return instance;
        }
    }

    // Optional: keeps selected kit modules on the grid (X/Z + 90 degree yaw) after every drag.
    [InitializeOnLoad]
    internal static class FacilityAutoSnap
    {
        private static double nextCheck;

        static FacilityAutoSnap() { EditorApplication.update += Update; }

        private static void Update()
        {
            if (!FacilityKitWindow.AutoSnap || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.timeSinceStartup < nextCheck) return;
            nextCheck = EditorApplication.timeSinceStartup + 0.15;
            if (GUIUtility.hotControl != 0) return;   // a handle is still being dragged
            float step = FacilityKitWindow.GridStep;
            foreach (var t in Selection.transforms)
            {
                if (t == null || t.GetComponent<FacilityModule>() == null) continue;
                var position = FacilityGrid.SnapPosition(t.position, step);
                var rotation = FacilityGrid.SnapRotation(t.rotation);
                if ((position - t.position).sqrMagnitude < 1e-8f && Quaternion.Angle(rotation, t.rotation) < 0.01f) continue;
                Undo.RecordObject(t, "Auto-snap facility module");
                t.SetPositionAndRotation(position, rotation);
            }
        }
    }
}
