using System.Collections.Generic;
using System.Linq;
using Jimmy.Facility.Editor;
using Jimmy.Weapons.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Jimmy.Weapons.Tests
{
    // Pure geometry tests: triangulation, extrusion, the procedural shotgun and the model fitter. No assets touched.
    public sealed class WeaponVisualsTests
    {
        private const float Eps = 1e-4f;

        private static float TriangleArea(IReadOnlyList<Vector2> p, List<int> t)
        {
            float area = 0f;
            for (int i = 0; i < t.Count; i += 3)
            {
                Vector2 a = p[t[i]], b = p[t[i + 1]], c = p[t[i + 2]];
                area += Mathf.Abs((b - a).x * (c - a).y - (b - a).y * (c - a).x) * 0.5f;
            }
            return area;
        }

        [Test]
        public void TriangulatesConvexAndConcaveOutlinesWithoutLosingArea()
        {
            var square = new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            var t = WeaponMeshBuilder.Triangulate(square);
            Assert.AreEqual(6, t.Count);
            Assert.AreEqual(1f, TriangleArea(square, t), Eps);

            var grip = ShotgunDesign.Parts().Single(p => p.name == "Grip").outline.ToList();
            if (WeaponMeshBuilder.SignedArea(grip) < 0) grip.Reverse();
            var g = WeaponMeshBuilder.Triangulate(grip);
            Assert.AreEqual((grip.Count - 2) * 3, g.Count, "ear clipping yields n - 2 triangles");
            Assert.AreEqual(Mathf.Abs(WeaponMeshBuilder.SignedArea(grip)), TriangleArea(grip, g), 1e-6f);
        }

        [Test]
        public void ExtrudedPartIsOutwardFacingAndSized()
        {
            var part = new WeaponPart("box", new[] { new Vector2(0, 0), new Vector2(0.4f, 0), new Vector2(0.4f, 0.1f), new Vector2(0, 0.1f) }, 0.02f, FacilitySlot.Dark);
            var mesh = WeaponMeshBuilder.Build("test", new[] { part }, out var slots);
            try
            {
                CollectionAssert.AreEqual(new[] { FacilitySlot.Dark }, slots);
                Assert.AreEqual(new Vector3(0.04f, 0.1f, 0.4f).ToString("F4"), mesh.bounds.size.ToString("F4"));
                AssertOutward(mesh);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void ProceduralShotgunMatchesTheReferenceLayout()
        {
            var mesh = WeaponMeshBuilder.Build("shotgun", ShotgunDesign.Parts(), out var slots);
            try
            {
                CollectionAssert.AreEquivalent(new[] { FacilitySlot.White, FacilitySlot.Dark, FacilitySlot.Cyan }, slots, "white / anthracite / cyan only");
                var b = mesh.bounds;
                Assert.AreEqual(ShotgunDesign.Length, b.size.z, 0.005f, "muzzle face to grip heel");
                Assert.Less(b.size.x, 0.08f, "slim side profile");
                AssertOutward(mesh);

                Assert.AreEqual(b.max.z, ShotgunDesign.Muzzle.z, 0.01f, "muzzle on the front face");
                Assert.Greater(ShotgunDesign.Muzzle.y, ShotgunDesign.Grip.y, "barrel above the grip");
                Assert.Less(ShotgunDesign.Grip.z, b.center.z, "grip behind the centre");
                Assert.Greater(ShotgunDesign.Eject.x, 0f, "ejection port on the right side");
                Assert.IsTrue(b.Contains(ShotgunDesign.Grip) && b.Contains(ShotgunDesign.Eject - Vector3.right * 0.002f));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        private static void AssertOutward(Mesh mesh)
        {
            var v = mesh.vertices; var n = mesh.normals;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var t = mesh.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    var cross = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    if (cross.sqrMagnitude < 1e-14f) continue;
                    Assert.Greater(Vector3.Dot(cross.normalized, n[t[i]]), 0.99f, "winding agrees with the flat normal");
                }
            }
        }

        // Blender-like pistol: barrel along -X (thin), grip hanging down (-Z) at the +X end, Z up.
        private static List<Vector3> BlenderPistol()
        {
            var points = new List<Vector3>();
            void Box(Vector3 min, Vector3 max)
            {
                for (int i = 0; i < 8; i++)
                    points.Add(new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z));
            }
            Box(new Vector3(-4.4f, -0.4f, 1.8f), new Vector3(0.8f, 0.4f, 2.9f));   // slide + barrel
            Box(new Vector3(-0.5f, -0.4f, -0.45f), new Vector3(0.8f, 0.4f, 1.8f)); // grip
            return points;
        }

        // Blender (x, y, z) -> a typical FBX/Unity import (-x, z, -y); the fitter must not depend on it.
        private static List<Vector3> AsImported(List<Vector3> p, Quaternion extra) =>
            p.Select(v => extra * new Vector3(-v.x, v.z, -v.y)).ToList();

        [TestCase(0f, 0f, 0f)]
        [TestCase(-90f, 0f, 0f)]
        [TestCase(0f, 180f, 0f)]
        [TestCase(90f, 90f, 0f)]
        public void FitterPutsTheMuzzleForwardAndTheBarrelUp(float rx, float ry, float rz)
        {
            var extra = Quaternion.Euler(rx, ry, rz);
            var points = AsImported(BlenderPistol(), extra);
            var fit = WeaponModelFitter.Fit(points, 0.34f);
            Assert.AreEqual(0.34f, fit.size.z, Eps, "barrel axis scaled to the target length");
            Assert.Less(fit.size.x, fit.size.y, "width is the smallest extent");

            Vector3 muzzle = fit.Apply(extra * new Vector3(4.4f, 2.35f, 0f));     // Blender (-4.4, 0, 2.35) imported
            Vector3 gripHeel = fit.Apply(extra * new Vector3(-0.2f, -0.45f, 0f)); // Blender (0.2, 0, -0.45)
            Assert.AreEqual(0.17f, muzzle.z, 0.002f, "muzzle on the +Z face");
            Assert.Greater(muzzle.y, 0f, "barrel above the centre");
            Assert.Less(gripHeel.y, 0f, "grip below");
            Assert.Less(gripHeel.z, 0f, "grip at the back");
        }

        [Test]
        public void FitterEstimatesTheMuzzleOnTheFrontFace()
        {
            var fit = WeaponModelFitter.Fit(AsImported(BlenderPistol(), Quaternion.Euler(0f, 90f, 0f)), 0.34f);
            Assert.AreEqual(0.17f, fit.frontCenter.z, 0.002f, "on the front face");
            Assert.AreEqual((2.35f - 1.225f) * 0.34f / 5.2f, fit.frontCenter.y, 0.002f, "middle of the slide height");
            Assert.AreEqual(0f, fit.frontCenter.x, 0.002f, "centre line");
        }

        [Test]
        public void MuzzleHintOverridesTheShapeHeuristic()
        {
            var points = AsImported(BlenderPistol(), Quaternion.identity);
            var hinted = WeaponModelFitter.Fit(points, 1f, new Vector3(-0.5f, 0f, 0f));   // claim the muzzle is at the grip end
            Assert.Less(hinted.Apply(new Vector3(4.4f, 2.35f, 0f)).z, 0f);
        }
    }
}
