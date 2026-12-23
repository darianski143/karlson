using UnityEngine;

namespace Jimmy.Facility
{
    public enum FacilityModuleKind
    {
        Wall = 0,
        WallWindow = 1,
        Floor = 2,
        Platform = 3,
        Column = 4,
        Doorframe = 5,
        WallrunPanel = 6,
    }

    // Marker on every Facility Kit prefab root. Pivot convention (4 m grid):
    // walls / doorframes / wall-run panels: bottom-left corner on the wall centre line, extending +X and +Y;
    // floors / platforms: corner of the walkable top surface, extending +X and +Z (top at local y = 0);
    // columns: centred on a grid intersection, extending +Y.
    [DisallowMultipleComponent]
    public sealed class FacilityModule : MonoBehaviour
    {
        public const float Cell = 4f;

        public FacilityModuleKind kind;
        [Tooltip("Local-space envelope of the module (equals the union of its root colliders).")]
        public Bounds localBounds;
        [Min(1)] public int widthCells = 1;
        [Tooltip("Generator version of this prefab; 'Build Facility Kit' regenerates prefabs older than their spec.")]
        public int kitVersion;

        private void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.1f, 0.9f, 1f, 0.8f);
            Gizmos.DrawWireCube(localBounds.center, localBounds.size);
            Gizmos.color = new Color(1f, 0.45f, 0.05f, 0.9f);
            Gizmos.DrawSphere(Vector3.zero, 0.1f);
        }
    }
}
