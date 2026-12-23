using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Jimmy.Facility.Editor
{
    // Material slot of a part. The order is also the submesh order after compaction.
    public enum FacilitySlot { White = 0, Floor = 1, Dark = 2, Cyan = 3, Orange = 4, Glass = 5, Red = 6, Green = 7 }

    public readonly struct FacilityPart
    {
        public readonly Bounds box;
        public readonly FacilitySlot slot;
        public FacilityPart(Bounds box, FacilitySlot slot) { this.box = box; this.slot = slot; }
    }

    // Combines axis-aligned boxes into one mesh with one submesh per used material slot.
    // UVs are box-projected in module space (1 UV unit = 4 m), so textures stay continuous
    // across neighbouring modules that sit on the 4 m grid.
    public static class FacilityMeshBuilder
    {
        public const float UvTile = 4f;
        public const int SlotCount = 8;

        public static Mesh Build(string name, IReadOnlyList<FacilityPart> parts, out FacilitySlot[] slots)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>[SlotCount];
            for (int i = 0; i < SlotCount; i++) triangles[i] = new List<int>();
            for (int i = 0; i < parts.Count; i++)
                AddBox(parts[i].box, triangles[(int)parts[i].slot], vertices, normals, uvs);

            var used = new List<FacilitySlot>();
            for (int i = 0; i < SlotCount; i++)
                if (triangles[i].Count > 0) used.Add((FacilitySlot)i);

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

        private static void AddBox(Bounds b, List<int> tris, List<Vector3> v, List<Vector3> n, List<Vector2> uv)
        {
            Vector3 min = b.min, max = b.max, s = b.size;
            // Each face: origin + two edges whose cross product points outward (Unity front-face rule).
            Face(new Vector3(max.x, min.y, min.z), new Vector3(0, s.y, 0), new Vector3(0, 0, s.z), tris, v, n, uv); // +X
            Face(min, new Vector3(0, 0, s.z), new Vector3(0, s.y, 0), tris, v, n, uv);                               // -X
            Face(new Vector3(min.x, max.y, min.z), new Vector3(0, 0, s.z), new Vector3(s.x, 0, 0), tris, v, n, uv); // +Y
            Face(min, new Vector3(s.x, 0, 0), new Vector3(0, 0, s.z), tris, v, n, uv);                               // -Y
            Face(new Vector3(min.x, min.y, max.z), new Vector3(s.x, 0, 0), new Vector3(0, s.y, 0), tris, v, n, uv); // +Z
            Face(min, new Vector3(0, s.y, 0), new Vector3(s.x, 0, 0), tris, v, n, uv);                               // -Z
        }

        private static void Face(Vector3 origin, Vector3 edgeA, Vector3 edgeB,
            List<int> tris, List<Vector3> v, List<Vector3> n, List<Vector2> uv)
        {
            Vector3 normal = Vector3.Cross(edgeA, edgeB);
            if (normal.sqrMagnitude < 1e-12f) return;
            normal.Normalize();
            int start = v.Count;
            AddVertex(origin, normal, v, n, uv);
            AddVertex(origin + edgeA, normal, v, n, uv);
            AddVertex(origin + edgeA + edgeB, normal, v, n, uv);
            AddVertex(origin + edgeB, normal, v, n, uv);
            tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
            tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
        }

        private static void AddVertex(Vector3 p, Vector3 normal, List<Vector3> v, List<Vector3> n, List<Vector2> uv)
        {
            v.Add(p); n.Add(normal); uv.Add(Project(p, normal));
        }

        public static Vector2 Project(Vector3 p, Vector3 normal)
        {
            float ax = Mathf.Abs(normal.x), ay = Mathf.Abs(normal.y), az = Mathf.Abs(normal.z);
            Vector2 q = ax >= ay && ax >= az ? new Vector2(p.z, p.y)
                : ay >= az ? new Vector2(p.x, p.z)
                : new Vector2(p.x, p.y);
            return q / UvTile;
        }
    }
}
