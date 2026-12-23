using System.Collections.Generic;
using Jimmy.Facility.Editor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Jimmy.Weapons.Editor
{
    // One side-profile shape extruded across the weapon's width (X). Outline points are (z, y) in metres:
    // +Z = towards the muzzle, +Y = up. Winding does not matter.
    public readonly struct WeaponPart
    {
        public readonly string name;
        public readonly Vector2[] outline;
        public readonly float halfWidth;
        public readonly FacilitySlot slot;

        public WeaponPart(string name, Vector2[] outline, float halfWidth, FacilitySlot slot)
        {
            this.name = name; this.outline = outline; this.halfWidth = halfWidth; this.slot = slot;
        }
    }

    // Flat-shaded low-poly mesh from extruded profiles, one submesh per used material slot (FacilitySlot order).
    public static class WeaponMeshBuilder
    {
        private const float UvTile = 4f, UvOffset = 0.25f;   // keep UVs away from the Facility textures' seam lines

        public static Mesh Build(string name, IReadOnlyList<WeaponPart> parts, out FacilitySlot[] slots)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>[FacilityMeshBuilder.SlotCount];
            for (int i = 0; i < triangles.Length; i++) triangles[i] = new List<int>();
            foreach (var part in parts) Extrude(part, triangles[(int)part.slot], vertices, normals, uvs);

            var used = new List<FacilitySlot>();
            for (int i = 0; i < triangles.Length; i++) if (triangles[i].Count > 0) used.Add((FacilitySlot)i);
            var mesh = new Mesh { name = name };
            mesh.indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = used.Count;
            for (int i = 0; i < used.Count; i++) mesh.SetTriangles(triangles[(int)used[i]], i, false);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            slots = used.ToArray();
            return mesh;
        }

        public static float SignedArea(IReadOnlyList<Vector2> p)
        {
            float a = 0f;
            for (int i = 0; i < p.Count; i++)
            {
                Vector2 u = p[i], v = p[(i + 1) % p.Count];
                a += u.x * v.y - v.x * u.y;
            }
            return a * 0.5f;
        }

        // Ear clipping for a simple counter-clockwise polygon. Returns index triples.
        public static List<int> Triangulate(IReadOnlyList<Vector2> p)
        {
            var result = new List<int>();
            var index = new List<int>();
            for (int i = 0; i < p.Count; i++) index.Add(i);
            int guard = p.Count * p.Count + 8;
            while (index.Count > 3 && guard-- > 0)
            {
                bool clipped = false;
                for (int i = 0; i < index.Count; i++)
                {
                    int a = index[(i + index.Count - 1) % index.Count], b = index[i], c = index[(i + 1) % index.Count];
                    if (Cross(p[b] - p[a], p[c] - p[b]) <= 1e-9f) continue;      // reflex or collinear
                    bool inside = false;
                    foreach (int k in index)
                        if (k != a && k != b && k != c && InTriangle(p[k], p[a], p[b], p[c])) { inside = true; break; }
                    if (inside) continue;
                    result.Add(a); result.Add(b); result.Add(c);
                    index.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (clipped) continue;
                // Degenerate input: drop a collinear vertex, otherwise fan the rest.
                int collinear = -1;
                for (int i = 0; i < index.Count && collinear < 0; i++)
                {
                    int a = index[(i + index.Count - 1) % index.Count], b = index[i], c = index[(i + 1) % index.Count];
                    if (Mathf.Abs(Cross(p[b] - p[a], p[c] - p[b])) <= 1e-9f) collinear = i;
                }
                if (collinear >= 0) { index.RemoveAt(collinear); continue; }
                for (int i = 1; i < index.Count - 1; i++) { result.Add(index[0]); result.Add(index[i]); result.Add(index[i + 1]); }
                return result;
            }
            if (index.Count == 3) { result.Add(index[0]); result.Add(index[1]); result.Add(index[2]); }
            return result;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(b - a, p - a), d2 = Cross(c - b, p - b), d3 = Cross(a - c, p - c);
            return d1 >= 0f && d2 >= 0f && d3 >= 0f;
        }

        private static void Extrude(WeaponPart part, List<int> tris, List<Vector3> v, List<Vector3> n, List<Vector2> uv)
        {
            var outline = new List<Vector2>(part.outline);
            if (outline.Count < 3) return;
            if (SignedArea(outline) < 0f) outline.Reverse();
            float x0 = -part.halfWidth, x1 = part.halfWidth;
            var caps = Triangulate(outline);
            for (int i = 0; i < caps.Count; i += 3)
            {
                Vector2 a = outline[caps[i]], b = outline[caps[i + 1]], c = outline[caps[i + 2]];
                Triangle(P(x1, a), P(x1, b), P(x1, c), Vector3.right, tris, v, n, uv);
                Triangle(P(x0, a), P(x0, b), P(x0, c), Vector3.left, tris, v, n, uv);
            }
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 p = outline[i], q = outline[(i + 1) % outline.Count], d = q - p;
                if (d.sqrMagnitude < 1e-12f) continue;
                Vector2 out2 = new Vector2(d.y, -d.x).normalized;           // outward for a CCW outline
                var outward = new Vector3(0f, out2.y, out2.x);
                Triangle(P(x0, p), P(x0, q), P(x1, q), outward, tris, v, n, uv);
                Triangle(P(x0, p), P(x1, q), P(x1, p), outward, tris, v, n, uv);
            }
        }

        private static Vector3 P(float x, Vector2 zy) => new Vector3(x, zy.y, zy.x);

        // Emits one flat triangle facing `normal` (Unity front face: cross(b - a, c - a) points to the viewer).
        private static void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 normal,
            List<int> tris, List<Vector3> v, List<Vector3> n, List<Vector2> uv)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f) { var t = b; b = c; c = t; }
            int start = v.Count;
            foreach (var p in new[] { a, b, c })
            {
                v.Add(p); n.Add(normal); uv.Add(FacilityMeshBuilder.Project(p, normal) * (FacilityMeshBuilder.UvTile / UvTile) + Vector2.one * UvOffset);
            }
            tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
        }
    }
}
