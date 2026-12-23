using System.Collections.Generic;
using UnityEngine;

namespace Jimmy.Facility.Editor
{
    public sealed class FacilityModuleSpec
    {
        public string name;
        public FacilityModuleKind kind;
        public Bounds envelope;
        public int widthCells = 1;
        public string tag = "Untagged";
        // Bump when the generated prefab changes; 'Build Facility Kit' regenerates older prefabs.
        public int version;
        public readonly List<FacilityPart> parts = new List<FacilityPart>();
        public readonly List<Bounds> colliders = new List<Bounds>();

        public FacilityModuleSpec Part(Bounds box, FacilitySlot slot) { parts.Add(new FacilityPart(box, slot)); return this; }
        public FacilityModuleSpec Collider(Bounds box) { colliders.Add(box); return this; }
    }

    // Pure geometry description of every kit piece. No assets are touched here, so it is unit-testable.
    // Rule: root colliders are the module envelope (flat, flush faces; no trim can snag the capsule).
    // Visual trims sit inside the envelope; only thin emissive strips may stand proud by <= 1 cm.
    // Interactive sub-parts (window pane + shards, door slats + status light) are described below the modules.
    public static class FacilityModules
    {
        public const float Cell = 4f;
        public const float Height = 4f;
        public const float HalfThickness = 0.15f;
        public const float FloorThickness = 0.2f;
        public const float DoorMinX = 0.8f, DoorMaxX = 3.2f, DoorHeight = 3f;
        public const float WindowMinX = 0.8f, WindowMaxX = 3.2f, WindowMinY = 1.2f, WindowMaxY = 2.8f;
        public const string WallRunTag = "WallRun";

        private const float T = HalfThickness;   // collider / trim face
        private const float Core = 0.13f;         // recessed white panel face
        private const float Strip = 0.14f;        // emissive strip face
        private const float Base = 0.3f;          // skirting height
        private const float Top = 3.75f;          // top trim start
        private const float FrameWidth = 0.1f;

        private static List<FacilityModuleSpec> all;
        public static IReadOnlyList<FacilityModuleSpec> All => all ??= Create();

        public static FacilityModuleSpec Get(FacilityModuleKind kind)
        {
            foreach (var spec in All) if (spec.kind == kind) return spec;
            throw new System.ArgumentOutOfRangeException(nameof(kind), kind, "No Facility Kit spec.");
        }

        public static Bounds Box(float x0, float y0, float z0, float x1, float y1, float z1)
        {
            var b = new Bounds();
            b.SetMinMax(new Vector3(Mathf.Min(x0, x1), Mathf.Min(y0, y1), Mathf.Min(z0, z1)),
                new Vector3(Mathf.Max(x0, x1), Mathf.Max(y0, y1), Mathf.Max(z0, z1)));
            return b;
        }

        private static List<FacilityModuleSpec> Create() => new List<FacilityModuleSpec>
        {
            Wall(), Window(), Floor(), Platform(), Column(), Doorframe(), WallrunPanel(),
        };

        private static FacilityModuleSpec Spec(string name, FacilityModuleKind kind, Bounds envelope, int cells, int version = 0) =>
            new FacilityModuleSpec { name = name, kind = kind, envelope = envelope, widthCells = cells, version = version };

        // Dark skirting + dark top trim (+ optional cyan light line under the top trim), both faces.
        private static void Shell(FacilityModuleSpec s, float length, bool lightLine)
        {
            s.Part(Box(0, 0, -T, length, Base, T), FacilitySlot.Dark);
            s.Part(Box(0, Top, -T, length, Height, T), FacilitySlot.Dark);
            if (lightLine) s.Part(Box(0.2f, 3.45f, -Strip, length - 0.2f, 3.53f, Strip), FacilitySlot.Cyan);
        }

        private static FacilityModuleSpec Wall()
        {
            var s = Spec("Wall_4x4", FacilityModuleKind.Wall, Box(0, 0, -T, Cell, Height, T), 1);
            Shell(s, Cell, true);
            s.Part(Box(0, Base, -Core, Cell, Top, Core), FacilitySlot.White);
            return s.Collider(s.envelope);
        }

        // v1: breakable pane (Breakable + FacilityGlassImpact + pre-fractured shards).
        private static FacilityModuleSpec Window()
        {
            const float x0 = WindowMinX, x1 = WindowMaxX, y0 = WindowMinY, y1 = WindowMaxY, f = FrameWidth;
            var s = Spec("Wall_4x4_Window", FacilityModuleKind.WallWindow, Box(0, 0, -T, Cell, Height, T), 1, version: 1);
            Shell(s, Cell, true);
            // White panel around the frame (stops at the frame's outer edge: no coplanar faces in the reveal).
            s.Part(Box(0, Base, -Core, Cell, y0 - f, Core), FacilitySlot.White);
            s.Part(Box(0, y1 + f, -Core, Cell, Top, Core), FacilitySlot.White);
            s.Part(Box(0, y0 - f, -Core, x0 - f, y1 + f, Core), FacilitySlot.White);
            s.Part(Box(x1 + f, y0 - f, -Core, Cell, y1 + f, Core), FacilitySlot.White);
            // Dark structural frame, flush with the envelope.
            s.Part(Box(x0 - f, y0 - f, -T, x1 + f, y0, T), FacilitySlot.Dark);
            s.Part(Box(x0 - f, y1, -T, x1 + f, y1 + f, T), FacilitySlot.Dark);
            s.Part(Box(x0 - f, y0, -T, x0, y1, T), FacilitySlot.Dark);
            s.Part(Box(x1, y0, -T, x1 + f, y1, T), FacilitySlot.Dark);
            s.Collider(Box(0, 0, -T, Cell, y0, T));
            s.Collider(Box(0, y1, -T, Cell, Height, T));
            s.Collider(Box(0, y0, -T, x0, y1, T));
            s.Collider(Box(x1, y0, -T, Cell, y1, T));
            return s;
        }

        private static FacilityModuleSpec Floor()
        {
            var s = Spec("Floor_4x4", FacilityModuleKind.Floor, Box(0, -FloorThickness, 0, Cell, 0, Cell), 1);
            s.Part(s.envelope, FacilitySlot.Floor);
            return s.Collider(s.envelope);
        }

        private static FacilityModuleSpec Platform()
        {
            var s = Spec("Platform_4x4", FacilityModuleKind.Platform, Box(0, -0.5f, 0, Cell, 0, Cell), 1);
            s.Part(Box(0, -0.5f, 0, Cell, -0.08f, Cell), FacilitySlot.Dark);
            s.Part(Box(0, -0.08f, 0, Cell, 0, Cell), FacilitySlot.Floor);
            // Safety-orange edge band on all four sides (1 cm proud).
            const float a = -0.3f, b = -0.24f, e = 0.01f;
            s.Part(Box(0.1f, a, -e, Cell - 0.1f, b, 0), FacilitySlot.Orange);
            s.Part(Box(0.1f, a, Cell, Cell - 0.1f, b, Cell + e), FacilitySlot.Orange);
            s.Part(Box(-e, a, 0.1f, 0, b, Cell - 0.1f), FacilitySlot.Orange);
            s.Part(Box(Cell, a, 0.1f, Cell + e, b, Cell - 0.1f), FacilitySlot.Orange);
            return s.Collider(s.envelope);
        }

        private static FacilityModuleSpec Column()
        {
            const float r = 0.3f;
            var s = Spec("Corner_Column_4m", FacilityModuleKind.Column, Box(-r, 0, -r, r, Height, r), 1);
            s.Part(s.envelope, FacilitySlot.Dark);
            s.Part(Box(-0.305f, 0.3f, -0.305f, 0.305f, 0.38f, 0.305f), FacilitySlot.Orange);
            // Cyan light edges on the four vertical corners (outside any wall that joins the column).
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    s.Part(Box(sx * 0.26f, 0.5f, sz * 0.26f, sx * 0.31f, 3.5f, sz * 0.31f), FacilitySlot.Cyan);
            return s.Collider(s.envelope);
        }

        // v1: animated shutter (FacilityDoor) replaces the instant on/off lockdown panel.
        private static FacilityModuleSpec Doorframe()
        {
            const float x0 = DoorMinX, x1 = DoorMaxX, h = DoorHeight, f = 0.15f;
            var s = Spec("Doorframe_Modular", FacilityModuleKind.Doorframe, Box(0, 0, -T, Cell, Height, T), 1, version: 1);
            s.Part(Box(0, 0, -T, x0 - f, Base, T), FacilitySlot.Dark);
            s.Part(Box(x1 + f, 0, -T, Cell, Base, T), FacilitySlot.Dark);
            s.Part(Box(0, Top, -T, Cell, Height, T), FacilitySlot.Dark);
            s.Part(Box(0, Base, -Core, x0 - f, h + f, Core), FacilitySlot.White);
            s.Part(Box(x1 + f, Base, -Core, Cell, h + f, Core), FacilitySlot.White);
            s.Part(Box(0, h + f, -Core, Cell, Top, Core), FacilitySlot.White);
            s.Part(Box(x0 - f, 0, -T, x0, h + f, T), FacilitySlot.Dark);
            s.Part(Box(x1, 0, -T, x1 + f, h + f, T), FacilitySlot.Dark);
            s.Part(Box(x0, h, -T, x1, h + f, T), FacilitySlot.Dark);
            s.Collider(Box(0, 0, -T, x0, Height, T));
            s.Collider(Box(x1, 0, -T, Cell, Height, T));
            s.Collider(Box(x0, h, -T, x1, Height, T));
            return s;
        }

        private static FacilityModuleSpec WallrunPanel()
        {
            const float length = Cell * 2;
            var s = Spec("Wallrun_Panel_Long", FacilityModuleKind.WallrunPanel, Box(0, 0, -T, length, Height, T), 2);
            s.tag = WallRunTag;
            Shell(s, length, true);
            s.Part(Box(0, Base, -Core, length, Top, Core), FacilitySlot.White);
            // Run band at hip-to-shoulder height: dark field, cyan centre line and 1 m ticks.
            s.Part(Box(0.02f, 1.2f, -0.135f, length - 0.02f, 2f, 0.135f), FacilitySlot.Dark);
            s.Part(Box(0.02f, 1.57f, -Strip, length - 0.02f, 1.63f, Strip), FacilitySlot.Cyan);
            for (float x = 0.5f; x < length; x += 1f)
                s.Part(Box(x - 0.03f, 1.3f, -0.142f, x + 0.03f, 1.9f, 0.142f), FacilitySlot.Cyan);
            // One flat collider over 8 m: one wall identity and no seams to snag on mid-run.
            return s.Collider(s.envelope);
        }

        // ---- Window pane (pane-local space: origin at the pane centre) ----

        public static Vector3 WindowCenter => new Vector3((WindowMinX + WindowMaxX) * 0.5f, (WindowMinY + WindowMaxY) * 0.5f, 0f);
        public static Vector2 WindowSize => new Vector2(WindowMaxX - WindowMinX, WindowMaxY - WindowMinY);
        public const int ShardColumns = 4, ShardRows = 3;
        public const float ShardThickness = 0.03f;
        public const float SensorDepth = 0.9f;     // trigger reach on each side of the pane

        public static List<FacilityPart> GlassParts()
        {
            Vector2 h = WindowSize * 0.5f;
            return new List<FacilityPart>
            {
                new FacilityPart(Box(-h.x, -h.y, -0.02f, h.x, h.y, 0.02f), FacilitySlot.Glass),
                new FacilityPart(Box(-0.03f, -h.y, -0.04f, 0.03f, h.y, 0.04f), FacilitySlot.Dark),   // mullion breaks with the pane
            };
        }

        public static Bounds GlassCollider
        {
            get { Vector2 h = WindowSize * 0.5f; return Box(-h.x, -h.y, -0.05f, h.x, h.y, 0.05f); }
        }

        public static Bounds GlassSensor
        {
            get { Vector2 h = WindowSize * 0.5f; return Box(-h.x, -h.y, -SensorDepth, h.x, h.y, SensorDepth); }
        }

        // Pre-fractured grid cell (pane-local), slightly shrunk so neighbours do not overlap when released.
        public static Bounds Shard(int column, int row)
        {
            Vector2 size = WindowSize, cell = new Vector2(size.x / ShardColumns, size.y / ShardRows);
            var center = new Vector3(-size.x * 0.5f + (column + 0.5f) * cell.x, -size.y * 0.5f + (row + 0.5f) * cell.y, 0f);
            return new Bounds(center, new Vector3(cell.x * 0.94f, cell.y * 0.94f, ShardThickness));
        }

        // ---- Door shutter (module space; each slat pivot at its bottom centre) ----

        public const int DoorSlatCount = 3;
        public static float SlatHeight => DoorHeight / DoorSlatCount;
        public static Vector3 DoorCenter => new Vector3((DoorMinX + DoorMaxX) * 0.5f, DoorHeight * 0.5f, 0f);
        public static Vector3 DoorOpeningSize => new Vector3(DoorMaxX - DoorMinX, DoorHeight, 2f * HalfThickness);

        // Nested depths so the slats telescope into the header without touching each other.
        private static readonly float[] SlatMinZ = { -0.11f, -0.035f, 0.045f };
        private static readonly float[] SlatMaxZ = { -0.045f, 0.035f, 0.11f };

        public static Vector3 SlatPosition(int i) => new Vector3(DoorCenter.x, i * SlatHeight, 0f);

        // Fully open, every slat is stacked in the header band [DoorHeight, DoorHeight + SlatHeight].
        public static float SlatTravel(int i) => DoorHeight - i * SlatHeight;

        public static List<FacilityPart> SlatParts(int i)
        {
            float w = (DoorMaxX - DoorMinX) * 0.5f, h = SlatHeight, z0 = SlatMinZ[i], z1 = SlatMaxZ[i];
            return new List<FacilityPart>
            {
                new FacilityPart(Box(-w, 0, z0, w, h, z1), FacilitySlot.Dark),
                new FacilityPart(Box(-w + 0.1f, h * 0.45f, z0 - 0.01f, w - 0.1f, h * 0.55f, z1 + 0.01f), FacilitySlot.Orange),
            };
        }

        // Full-depth colliders (no tunnelling at sprint speed); slats are kinematic so overlaps are harmless.
        public static Bounds SlatCollider(int i)
        {
            float w = (DoorMaxX - DoorMinX) * 0.5f;
            return Box(-w, 0, -0.11f, w, SlatHeight, 0.11f);
        }

        public static List<FacilityPart> StatusLightParts() => new List<FacilityPart>
        {
            new FacilityPart(Box(1.4f, 3.32f, -Strip, 2.6f, 3.4f, Strip), FacilitySlot.Orange),
        };
    }
}
