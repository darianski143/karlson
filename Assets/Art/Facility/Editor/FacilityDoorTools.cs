using System.Collections.Generic;
using Jimmy.Combat;
using UnityEditor;
using UnityEngine;

namespace Jimmy.Facility.Editor
{
    public static class FacilityDoorTools
    {
        private const string LinkMenu = "Jimmy/Environment/Link Selected Doors To Encounter";
        private const string ProximityMenu = "Jimmy/Environment/Set Selected Doors To Proximity";

        // Select an EncounterDirector plus any rooms / doorframes; every FacilityDoor below the selection becomes a
        // Lockdown door of that encounter. exitDoor = locked until Cleared; otherwise locked only while Running.
        [MenuItem(LinkMenu, false, 70)]
        public static void LinkSelected() => Link(Selection.gameObjects, true);

        [MenuItem(ProximityMenu, false, 71)]
        public static void ProximitySelected()
        {
            foreach (var door in Doors(Selection.gameObjects))
                Configure(door, d => { d.mode = FacilityDoorMode.Proximity; d.encounter = null; });
        }

        [MenuItem(LinkMenu, true)]
        [MenuItem(ProximityMenu, true)]
        private static bool HasSelection() => Selection.gameObjects.Length > 0;

        public static int Link(GameObject[] selection, bool exitDoor)
        {
            EncounterDirector director = null;
            foreach (var go in selection)
            {
                director = go.GetComponentInChildren<EncounterDirector>(true);
                if (director != null) break;
            }
            if (director == null)
            {
                EditorUtility.DisplayDialog("Link doors", "Select an EncounterDirector together with the doors (or rooms) to link.", "OK");
                return 0;
            }
            int count = 0;
            foreach (var door in Doors(selection))
            {
                Configure(door, d =>
                {
                    d.mode = FacilityDoorMode.Lockdown;
                    d.encounter = director;
                    d.lockUntilEncounterCleared = exitDoor;
                    d.lockWhileEncounterRuns = true;
                });
                count++;
            }
            Debug.Log($"Linked {count} facility door(s) to {director.name}.", director);
            return count;
        }

        private static IEnumerable<FacilityDoor> Doors(GameObject[] selection)
        {
            var seen = new HashSet<FacilityDoor>();
            foreach (var go in selection)
                foreach (var door in go.GetComponentsInChildren<FacilityDoor>(true))
                    if (seen.Add(door)) yield return door;
        }

        private static void Configure(FacilityDoor door, System.Action<FacilityDoor> change)
        {
            Undo.RecordObject(door, "Configure facility door");
            change(door);
            if (PrefabUtility.IsPartOfPrefabInstance(door)) PrefabUtility.RecordPrefabInstancePropertyModifications(door);
            EditorUtility.SetDirty(door);
        }
    }
}
