using System.Collections.Generic;
using UnityEngine;

namespace Jimmy.Facility.Editor
{
    public struct FacilityPlacement
    {
        public FacilityModuleKind kind;
        public Vector3 position;   // local to the assembly root (room / corridor corner)
        public float yaw;
        public string group;       // hierarchy path; "Walls/..." groups share one WallSurface identity
    }

    public sealed class FacilityRoomOptions
    {
        public int cellsX = 4, cellsZ = 4;   // 4 m cells -> 16 x 16 m
        public bool ceiling;
        public bool wallrunWest = true;
        public bool doorSouth = true;
        public bool doorEast = true;
        public bool windowsNorth = true;
        public bool platforms = true;
        public bool lights = true;
    }

    public sealed class FacilityCorridorOptions
    {
        public int lengthCells = 4;           // runs along +X, 4 m wide
        public bool wallrun = true;
        public bool endDoor = true;
        public bool ceiling;
        public bool startColumns = true;      // false when the corridor starts at an existing doorway
        public bool lights = true;
    }

    public sealed class FacilityPlan
    {
        public Vector3 size;
        public readonly List<FacilityPlacement> modules = new List<FacilityPlacement>();
        public readonly List<Vector3> lights = new List<Vector3>();

        public void Add(FacilityModuleKind kind, Vector3 position, float yaw, string group) =>
            modules.Add(new FacilityPlacement { kind = kind, position = Clean(position), yaw = yaw, group = group });

        private static Vector3 Clean(Vector3 p) => new Vector3(Round(p.x), Round(p.y), Round(p.z));
        private static float Round(float v) { float r = Mathf.Round(v * 1000f) / 1000f; return r == 0f ? 0f : r; }
    }

    // Pure layout planning on the 4 m grid. Assembly into the scene happens in FacilityAssembler.
    public static class FacilityLayout
    {
        private const float C = FacilityModules.Cell;
        private const float AlongX = 0f, AlongZ = -90f;   // yaw that maps module +X onto world +X / +Z

        public static FacilityPlan PlanRoom(FacilityRoomOptions o)
        {
            int w = Mathf.Clamp(o.cellsX, 1, 32), l = Mathf.Clamp(o.cellsZ, 1, 32);
            var plan = new FacilityPlan { size = new Vector3(w * C, FacilityModules.Height, l * C) };
            for (int x = 0; x < w; x++)
                for (int z = 0; z < l; z++)
                {
                    plan.Add(FacilityModuleKind.Floor, new Vector3(x * C, 0, z * C), 0, "Floor");
                    if (o.ceiling)
                        plan.Add(FacilityModuleKind.Floor, new Vector3(x * C, FacilityModules.Height + FacilityModules.FloorThickness, z * C), 0, "Ceiling");
                }

            int southDoor = o.doorSouth ? (w - 1) / 2 : -1;
            int eastDoor = o.doorEast ? (l - 1) / 2 : -1;
            Edge(plan, "Walls/South", Vector3.zero, AlongX, w, i => i == southDoor ? FacilityModuleKind.Doorframe : FacilityModuleKind.Wall, false);
            Edge(plan, "Walls/North", new Vector3(0, 0, l * C), AlongX, w,
                i => o.windowsNorth && i > 0 && i < w - 1 ? FacilityModuleKind.WallWindow : FacilityModuleKind.Wall, false);
            Edge(plan, "Walls/West", Vector3.zero, AlongZ, l, i => FacilityModuleKind.Wall, o.wallrunWest);
            Edge(plan, "Walls/East", new Vector3(w * C, 0, 0), AlongZ, l, i => i == eastDoor ? FacilityModuleKind.Doorframe : FacilityModuleKind.Wall, false);

            // Columns on perimeter grid points; none inside a wall-run edge (they would stand proud of the run face).
            var points = new List<Vector2Int>();
            for (int i = 0; i <= w; i++) { AddPoint(points, i, 0); AddPoint(points, i, l); }
            for (int j = 0; j <= l; j++)
            {
                if (!o.wallrunWest || j == 0 || j == l) AddPoint(points, 0, j);
                AddPoint(points, w, j);
            }
            foreach (var p in points) plan.Add(FacilityModuleKind.Column, new Vector3(p.x * C, 0, p.y * C), 0, "Columns");

            if (o.platforms && w >= 2 && l >= 2)
            {
                int px = w / 2, pz = l / 2;
                plan.Add(FacilityModuleKind.Platform, new Vector3(px * C, 1f, pz * C), 0, "Platforms");
                if (px + 1 < w) plan.Add(FacilityModuleKind.Platform, new Vector3((px + 1) * C, 2f, pz * C), 0, "Platforms");
            }
            if (o.lights) Lights(plan, w, l, 0f);
            return plan;
        }

        public static FacilityPlan PlanCorridor(FacilityCorridorOptions o)
        {
            int n = Mathf.Clamp(o.lengthCells, 1, 64);
            var plan = new FacilityPlan { size = new Vector3(n * C, FacilityModules.Height, C) };
            for (int x = 0; x < n; x++)
            {
                plan.Add(FacilityModuleKind.Floor, new Vector3(x * C, 0, 0), 0, "Floor");
                if (o.ceiling)
                    plan.Add(FacilityModuleKind.Floor, new Vector3(x * C, FacilityModules.Height + FacilityModules.FloorThickness, 0), 0, "Ceiling");
            }
            Edge(plan, "Walls/South", Vector3.zero, AlongX, n, i => FacilityModuleKind.Wall, o.wallrun);
            Edge(plan, "Walls/North", new Vector3(0, 0, C), AlongX, n, i => FacilityModuleKind.Wall, o.wallrun);
            if (o.endDoor) plan.Add(FacilityModuleKind.Doorframe, new Vector3(n * C, 0, 0), AlongZ, "Walls/End");
            if (o.startColumns)
            {
                plan.Add(FacilityModuleKind.Column, Vector3.zero, 0, "Columns");
                plan.Add(FacilityModuleKind.Column, new Vector3(0, 0, C), 0, "Columns");
            }
            plan.Add(FacilityModuleKind.Column, new Vector3(n * C, 0, 0), 0, "Columns");
            plan.Add(FacilityModuleKind.Column, new Vector3(n * C, 0, C), 0, "Columns");
            if (o.lights) Lights(plan, n, 1, 0f);
            return plan;
        }

        // Walks one edge; on wall-run edges consecutive plain walls are merged into 8 m panels.
        private static void Edge(FacilityPlan plan, string group, Vector3 start, float yaw, int cells,
            System.Func<int, FacilityModuleKind> pick, bool wallrun)
        {
            Vector3 direction = Quaternion.Euler(0, yaw, 0) * Vector3.right;
            for (int i = 0; i < cells;)
            {
                var kind = pick(i);
                if (wallrun && kind == FacilityModuleKind.Wall && i + 1 < cells && pick(i + 1) == FacilityModuleKind.Wall)
                    kind = FacilityModuleKind.WallrunPanel;
                plan.Add(kind, start + direction * (i * C), yaw, group);
                i += FacilityModules.Get(kind).widthCells;
            }
        }

        private static void AddPoint(List<Vector2Int> points, int x, int z)
        {
            var p = new Vector2Int(x, z);
            if (!points.Contains(p)) points.Add(p);
        }

        private static void Lights(FacilityPlan plan, int w, int l, float y0)
        {
            float y = y0 + FacilityModules.Height - 0.5f;
            for (int a = 0; a < (w + 1) / 2; a++)
                for (int b = 0; b < (l + 1) / 2; b++)
                    plan.lights.Add(new Vector3(Mathf.Min(C + 2 * C * a, w * C - C / 2), y, Mathf.Min(C + 2 * C * b, l * C - C / 2)));
        }
    }
}
