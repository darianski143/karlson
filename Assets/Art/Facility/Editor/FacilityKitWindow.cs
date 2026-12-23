using UnityEditor;
using UnityEngine;

namespace Jimmy.Facility.Editor
{
    public sealed class FacilityKitWindow : EditorWindow
    {
        private const string AutoSnapKey = "Jimmy.FacilityKit.AutoSnap";
        private const string StepKey = "Jimmy.FacilityKit.GridStep";
        private static readonly string[] StepLabels = { "2 m", "4 m" };

        private readonly FacilityRoomOptions room = new FacilityRoomOptions();
        private readonly FacilityCorridorOptions corridor = new FacilityCorridorOptions();
        private Vector3 origin;
        private Vector2 scroll;

        public static float GridStep
        {
            get => EditorPrefs.GetFloat(StepKey, FacilityGrid.Coarse);
            set => EditorPrefs.SetFloat(StepKey, value);
        }

        public static bool AutoSnap
        {
            get => EditorPrefs.GetBool(AutoSnapKey, false);
            set => EditorPrefs.SetBool(AutoSnapKey, value);
        }

        [MenuItem("Jimmy/Environment/Facility Kit Builder...", false, 30)]
        public static void Open() => GetWindow<FacilityKitWindow>("Facility Kit");

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);

            EditorGUILayout.LabelField("Grid", EditorStyles.boldLabel);
            int current = GridStep <= FacilityGrid.Fine ? 0 : 1;
            int chosen = GUILayout.Toolbar(current, StepLabels);
            if (chosen != current) GridStep = chosen == 0 ? FacilityGrid.Fine : FacilityGrid.Coarse;
            bool auto = EditorGUILayout.ToggleLeft("Auto-snap selected kit modules (X/Z + 90 deg yaw)", AutoSnap);
            if (auto != AutoSnap) AutoSnap = auto;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Snap selection")) FacilityGridTools.SnapSelection(GridStep);
                if (GUILayout.Button("Rotate 90 deg")) FacilityGridTools.RotateSelection(90f);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Kit assets", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Build missing")) FacilityKitBuilder.BuildMissing();
                if (GUILayout.Button("Rebuild (overwrite)")) { FacilityKitBuilder.Rebuild(); GUIUtility.ExitGUI(); }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Place module at scene view pivot", EditorStyles.boldLabel);
            foreach (var spec in FacilityModules.All)
                if (GUILayout.Button(spec.name)) FacilityGridTools.PlaceModule(spec.kind, GridStep);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Assembly origin (corner)", EditorStyles.boldLabel);
            origin = EditorGUILayout.Vector3Field(GUIContent.none, origin);
            if (GUILayout.Button("Use scene view pivot"))
            {
                origin = FacilityGrid.SnapPosition(FacilityGridTools.ScenePivot(), FacilityGrid.Coarse);
                origin.y = 0f;
            }
            Vector3 snappedOrigin = FacilityGrid.SnapPosition(origin, FacilityGrid.Coarse, 0.5f);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Room", EditorStyles.boldLabel);
            room.cellsX = EditorGUILayout.IntSlider("Cells X (4 m)", room.cellsX, 1, 12);
            room.cellsZ = EditorGUILayout.IntSlider("Cells Z (4 m)", room.cellsZ, 1, 12);
            room.wallrunWest = EditorGUILayout.Toggle("Wall-run panels (west)", room.wallrunWest);
            room.doorSouth = EditorGUILayout.Toggle("Door (south)", room.doorSouth);
            room.doorEast = EditorGUILayout.Toggle("Door (east)", room.doorEast);
            room.windowsNorth = EditorGUILayout.Toggle("Windows (north)", room.windowsNorth);
            room.platforms = EditorGUILayout.Toggle("Test platforms", room.platforms);
            room.ceiling = EditorGUILayout.Toggle("Ceiling", room.ceiling);
            room.lights = EditorGUILayout.Toggle("Point lights", room.lights);
            if (GUILayout.Button($"Build room {room.cellsX * 4}x{room.cellsZ * 4} m at {snappedOrigin}"))
                Select(FacilityRoomBuilder.BuildRoom(room, snappedOrigin));

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Corridor (+X, 4 m wide)", EditorStyles.boldLabel);
            corridor.lengthCells = EditorGUILayout.IntSlider("Length cells (4 m)", corridor.lengthCells, 1, 16);
            corridor.wallrun = EditorGUILayout.Toggle("Wall-run panels", corridor.wallrun);
            corridor.endDoor = EditorGUILayout.Toggle("End doorframe", corridor.endDoor);
            corridor.startColumns = EditorGUILayout.Toggle("Start columns", corridor.startColumns);
            corridor.ceiling = EditorGUILayout.Toggle("Ceiling", corridor.ceiling);
            corridor.lights = EditorGUILayout.Toggle("Point lights", corridor.lights);
            if (GUILayout.Button($"Build corridor {corridor.lengthCells * 4} m at {snappedOrigin}"))
                Select(FacilityRoomBuilder.BuildCorridor(corridor, snappedOrigin));

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Doors (select an EncounterDirector + doors / rooms)", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Link as exit")) { FacilityDoorTools.Link(Selection.gameObjects, true); GUIUtility.ExitGUI(); }
                if (GUILayout.Button("Link as entry")) { FacilityDoorTools.Link(Selection.gameObjects, false); GUIUtility.ExitGUI(); }
                if (GUILayout.Button("Proximity")) FacilityDoorTools.ProximitySelected();
            }

            EditorGUILayout.Space();
            if (GUILayout.Button("Open / create showcase scene")) { FacilityRoomBuilder.OpenShowcase(); GUIUtility.ExitGUI(); }
            EditorGUILayout.HelpBox(
                "Pivots: walls at their bottom-left corner on the wall centre line, floors at the top-surface corner, columns centred on grid points. " +
                "Doors: proximity by default; 'Link as exit' = locked (red) until the encounter is cleared, 'Link as entry' = locked only while it runs. " +
                "Windows shatter from bullets, explosions, thrown weapons and fast player impacts. Re-bake the NavMesh after building.",
                MessageType.Info);

            EditorGUILayout.EndScrollView();
        }

        private static void Select(GameObject root)
        {
            if (root == null) return;
            Selection.activeGameObject = root;
            if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        }
    }
}
