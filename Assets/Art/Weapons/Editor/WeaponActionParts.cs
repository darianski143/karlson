using System.Collections.Generic;
using System.Linq;
using Jimmy.Facility.Editor;
using UnityEditor;
using UnityEngine;

namespace Jimmy.Weapons.Editor
{
    // Separates the moving parts of single-mesh weapons inside the existing prefab (object ids are kept, so scene
    // pickups and hand edits survive): pistol -> "Slide", procedural shotgun -> "Pump".
    // A model that already contains an object with that name is left alone.
    public static class WeaponActionParts
    {
        public const string Slide = "Slide", Pump = "Pump";

        public static void Ensure(WeaponVisualSpec spec, string prefabPath, Material[] palette)
        {
            if (spec != WeaponVisualSpecs.Pistol && spec != WeaponVisualSpecs.Shotgun) return;
            string part = spec == WeaponVisualSpecs.Pistol ? Slide : Pump;
            if (spec == WeaponVisualSpecs.Pistol) MakeSlideDoubleSided();
            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                if (root.GetComponentsInChildren<Transform>(true).Any(t => t.name == part)) return;
                bool changed = false;
                if (spec == WeaponVisualSpecs.Pistol) changed = SplitPistol(root, palette);
                else
                {
                    var filter = root.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.sharedMesh != null && f.sharedMesh.name == "SM_Weapon_Shotgun");
                    if (filter != null) { WeaponVisualsBuilder.RebuildShotgunBody(); WeaponVisualsBuilder.AddShotgunPump(filter.transform, palette); changed = true; }
                }
                if (!changed) { Debug.LogWarning($"{spec.prefabName}: no separate '{part}' and the model could not be split; it fires without that part moving."); return; }
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                if (spec == WeaponVisualSpecs.Pistol) MakeSlideDoubleSided();
                Debug.Log($"{spec.prefabName}: '{part}' is now a separate moving part.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private const string DoubleSided = "double-sided";

        // The model has no inner walls, so an open slide would be see-through at the ejection port.
        private static void MakeSlideDoubleSided()
        {
            string path = $"{WeaponVisualSpecs.MeshFolder}/SM_Weapon_Pistol_Slide.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            var importer = AssetImporter.GetAtPath(path);
            if (mesh == null || importer == null || importer.userData == DoubleSided) return;
            AddBackFaces(mesh);
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssetIfDirty(mesh);
            importer.userData = DoubleSided;
            importer.SaveAndReimport();
        }

        public static void AddBackFaces(Mesh mesh)
        {
            int count = mesh.vertexCount;
            var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv;
            var tris = new int[mesh.subMeshCount][];
            for (int s = 0; s < tris.Length; s++)
            {
                var front = mesh.GetTriangles(s);
                var both = new int[front.Length * 2];
                for (int i = 0; i < front.Length; i += 3)
                {
                    both[i] = front[i]; both[i + 1] = front[i + 1]; both[i + 2] = front[i + 2];
                    int b = front.Length + i;
                    both[b] = front[i] + count; both[b + 1] = front[i + 2] + count; both[b + 2] = front[i + 1] + count;
                }
                tris[s] = both;
            }
            if (count * 2 > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v.Concat(v).ToList());
            mesh.SetNormals(n.Concat(n.Select(x => -x)).ToList());
            if (uv.Length == count) mesh.SetUVs(0, uv.Concat(uv).ToList());
            for (int s = 0; s < tris.Length; s++) mesh.SetTriangles(tris[s], s, false);
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
        }

        private static bool SplitPistol(GameObject root, Material[] palette)
        {
            var filter = root.GetComponentsInChildren<MeshFilter>(true).OrderByDescending(f => f.sharedMesh != null ? f.sharedMesh.vertexCount : 0).FirstOrDefault();
            var box = root.GetComponent<BoxCollider>();
            if (filter == null || filter.sharedMesh == null || box == null) return false;
            var renderer = filter.GetComponent<MeshRenderer>();
            var toWeapon = root.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var source = filter.sharedMesh;
            var half = box.size * 0.5f;
            if (!Split(source, toWeapon, half, out var slide, out var frame)) return false;
            CapFrame(frame, toWeapon.inverse, toWeapon, half, DarkSubmesh(renderer.sharedMaterials, palette));
            slide.name = "SM_Weapon_Pistol_Slide"; frame.name = "SM_Weapon_Pistol_Frame";
            filter.sharedMesh = WeaponVisualsBuilder.SaveMesh(frame);
            var go = new GameObject(Slide);
            go.transform.SetParent(filter.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = WeaponVisualsBuilder.SaveMesh(slide);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = renderer.sharedMaterials;
            r.shadowCastingMode = renderer.shadowCastingMode;
            return true;
        }

        private static int DarkSubmesh(Material[] materials, Material[] palette)
        {
            int index = System.Array.IndexOf(materials, palette[(int)FacilitySlot.Dark]);
            return index < 0 ? 0 : index;
        }

        // Measured on pistol.blend: everything above this height is slide, except the barrel tube inside it.
        // Coordinates are normalised to the half-extents of the physical box.
        public const float SlideBottom = 0.503f;
        private const float BarrelWidth = 0.825f, BarrelBottom = 0.55f, BarrelTop = 0.915f, BarrelBack = -0.365f;

        public static bool IsSlide(Vector3 a, Vector3 b, Vector3 c)
        {
            if (Mathf.Min(a.y, Mathf.Min(b.y, c.y)) < SlideBottom) return false;
            return !(InBarrel(a) && InBarrel(b) && InBarrel(c));
        }

        private static bool InBarrel(Vector3 p) =>
            Mathf.Abs(p.x) <= BarrelWidth && p.y >= BarrelBottom && p.y <= BarrelTop && p.z >= BarrelBack;

        public static bool Split(Mesh source, Matrix4x4 toWeapon, Vector3 half, out Mesh slide, out Mesh frame)
        {
            slide = frame = null;
            var vertices = source.vertices;
            var normalised = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = toWeapon.MultiplyPoint3x4(vertices[i]);
                normalised[i] = new Vector3(p.x / half.x, p.y / half.y, p.z / half.z);
            }
            var slideTris = new List<int>[source.subMeshCount];
            var frameTris = new List<int>[source.subMeshCount];
            int slideCount = 0, frameCount = 0;
            for (int s = 0; s < source.subMeshCount; s++)
            {
                slideTris[s] = new List<int>(); frameTris[s] = new List<int>();
                var tris = source.GetTriangles(s);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    bool moving = IsSlide(normalised[tris[i]], normalised[tris[i + 1]], normalised[tris[i + 2]]);
                    var target = moving ? slideTris[s] : frameTris[s];
                    target.Add(tris[i]); target.Add(tris[i + 1]); target.Add(tris[i + 2]);
                    if (moving) slideCount++; else frameCount++;
                }
            }
            if (slideCount == 0 || frameCount == 0) return false;
            slide = Extract(source, slideTris); frame = Extract(source, frameTris);
            return true;
        }

        private static Mesh Extract(Mesh source, List<int>[] submeshes)
        {
            var map = new Dictionary<int, int>();
            var order = new List<int>();
            foreach (var tris in submeshes)
                for (int i = 0; i < tris.Count; i++)
                {
                    if (!map.TryGetValue(tris[i], out int index)) { index = order.Count; map[tris[i]] = index; order.Add(tris[i]); }
                    tris[i] = index;
                }
            var mesh = new Mesh { indexFormat = source.indexFormat };
            var v = source.vertices; var n = source.normals; var uv = source.uv;
            mesh.SetVertices(order.Select(i => v[i]).ToList());
            if (n.Length == v.Length) mesh.SetNormals(order.Select(i => n[i]).ToList());
            if (uv.Length == v.Length) mesh.SetUVs(0, order.Select(i => uv[i]).ToList());
            mesh.subMeshCount = submeshes.Length;                 // same slots as the source, so materials line up
            for (int s = 0; s < submeshes.Length; s++) mesh.SetTriangles(submeshes[s], s, false);
            if (n.Length != v.Length) mesh.RecalculateNormals();
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
            return mesh;
        }

        // The frame is an open trough under the slide; close it so the inside is not see-through when the slide is back.
        private static void CapFrame(Mesh frame, Matrix4x4 fromWeapon, Matrix4x4 toWeapon, Vector3 half, int submesh)
        {
            float y = SlideBottom * half.y;
            float x0 = float.PositiveInfinity, x1 = float.NegativeInfinity, z0 = x0, z1 = x1;
            var vertices = frame.vertices.ToList();
            foreach (var vertex in vertices)
            {
                var p = toWeapon.MultiplyPoint3x4(vertex);
                if (Mathf.Abs(p.y - y) > 0.02f * half.y) continue;     // rim of the trough
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z);
            }
            if (x1 <= x0 || z1 <= z0) return;
            var normals = frame.normals.ToList(); var uvs = frame.uv.ToList();
            int start = vertices.Count;
            var up = fromWeapon.MultiplyVector(Vector3.up).normalized;
            foreach (var corner in new[] { new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0) })
            {
                vertices.Add(fromWeapon.MultiplyPoint3x4(corner)); normals.Add(up);
                if (uvs.Count > 0) uvs.Add(Vector2.one * 0.25f);
            }
            var tris = frame.GetTriangles(submesh).ToList();
            int[] quad = { start, start + 1, start + 2, start, start + 2, start + 3 };
            bool flipped = Vector3.Dot(Vector3.Cross(vertices[start + 1] - vertices[start], vertices[start + 2] - vertices[start]), up) < 0f;
            for (int i = 0; i < quad.Length; i += 3)
            { tris.Add(quad[i]); tris.Add(quad[i + (flipped ? 2 : 1)]); tris.Add(quad[i + (flipped ? 1 : 2)]); }
            frame.SetVertices(vertices); frame.SetNormals(normals);
            if (uvs.Count > 0) frame.SetUVs(0, uvs);
            frame.SetTriangles(tris, submesh, false);
            frame.RecalculateBounds(); frame.RecalculateTangents();
        }
    }
}
