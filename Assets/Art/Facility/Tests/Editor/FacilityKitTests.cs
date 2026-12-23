using System.Linq;
using Jimmy.Facility.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Jimmy.Facility.Tests
{
    // Pure geometry/layout tests: no assets are created or modified.
    public sealed class FacilityKitTests
    {
        private const float Eps = 1e-4f;

        [Test]
        public void SnapRoundsToNearestGridLine()
        {
            Assert.AreEqual(4f, FacilityGrid.Snap(5.9f, 4f), Eps);
            Assert.AreEqual(8f, FacilityGrid.Snap(6.1f, 4f), Eps);
            Assert.AreEqual(-2f, FacilityGrid.Snap(-2.9f, 2f), Eps);
            Assert.AreEqual(3.3f, FacilityGrid.Snap(3.3f, 0f), Eps);
        }

        [Test]
        public void SnapPositionKeepsHeightUnlessAsked()
        {
            var p = new Vector3(5.1f, 1.37f, -7.9f);
            AssertVector(new Vector3(4f, 1.37f, -8f), FacilityGrid.SnapPosition(p, 4f));
            AssertVector(new Vector3(6f, 1.5f, -8f), FacilityGrid.SnapPosition(p, 2f, 0.5f));
        }

        [Test]
        public void SnapRotationKeepsOnlyQuarterTurnYaw()
        {
            var r = FacilityGrid.SnapRotation(Quaternion.Euler(10f, 93f, 4f)).eulerAngles;
            Assert.AreEqual(0f, Mathf.DeltaAngle(r.x, 0f), 0.01f);
            Assert.AreEqual(0f, Mathf.DeltaAngle(r.y, 90f), 0.01f);
            Assert.AreEqual(0f, Mathf.DeltaAngle(r.z, 0f), 0.01f);
            Assert.AreEqual(270f, FacilityGrid.SnapYaw(-91f), Eps);
        }

        [Test]
        public void EveryKindHasExactlyOneSpec()
        {
            foreach (FacilityModuleKind kind in System.Enum.GetValues(typeof(FacilityModuleKind)))
                Assert.AreEqual(1, FacilityModules.All.Count(s => s.kind == kind), kind.ToString());
        }

        [Test]
        public void PartsStayInsideEnvelope()
        {
            foreach (var spec in FacilityModules.All)
            {
                var envelope = spec.envelope;
                envelope.Expand(0.025f * 2f);   // emissive strips may stand <= 1 cm proud
                foreach (var part in spec.parts)
                    Assert.IsTrue(envelope.Contains(part.box.min) && envelope.Contains(part.box.max), $"{spec.name}: {part.box}");
            }
        }

        [Test]
        public void RootCollidersExactlyFillTheEnvelope()
        {
            foreach (var spec in FacilityModules.All)
            {
                Assert.IsNotEmpty(spec.colliders, spec.name);
                var union = spec.colliders[0];
                foreach (var c in spec.colliders) union.Encapsulate(c);
                AssertVector(spec.envelope.min, union.min, spec.name);
                AssertVector(spec.envelope.max, union.max, spec.name);
            }
        }

        [Test]
        public void ModulesUseGridAlignedPivots()
        {
            foreach (var spec in FacilityModules.All)
            {
                var e = spec.envelope;
                switch (spec.kind)
                {
                    case FacilityModuleKind.Column:
                        Assert.AreEqual(0f, e.center.x, Eps); Assert.AreEqual(0f, e.center.z, Eps);
                        Assert.AreEqual(0f, e.min.y, Eps); Assert.AreEqual(FacilityModules.Height, e.max.y, Eps);
                        break;
                    case FacilityModuleKind.Floor:
                    case FacilityModuleKind.Platform:
                        AssertVector(Vector3.zero, new Vector3(e.min.x, e.max.y, e.min.z), spec.name);
                        Assert.AreEqual(FacilityModules.Cell, e.size.x, Eps); Assert.AreEqual(FacilityModules.Cell, e.size.z, Eps);
                        break;
                    default:
                        Assert.AreEqual(0f, e.min.x, Eps, spec.name); Assert.AreEqual(0f, e.min.y, Eps, spec.name);
                        Assert.AreEqual(0f, e.center.z, Eps, spec.name);
                        Assert.AreEqual(FacilityModules.Height, e.max.y, Eps, spec.name);
                        Assert.AreEqual(spec.widthCells * FacilityModules.Cell, e.size.x, Eps, spec.name);
                        break;
                }
            }
        }

        [Test]
        public void WallrunPanelIsOneFlatColliderOverTwoCells()
        {
            var spec = FacilityModules.Get(FacilityModuleKind.WallrunPanel);
            Assert.AreEqual(1, spec.colliders.Count);
            Assert.AreEqual(2, spec.widthCells);
            Assert.AreEqual(8f, spec.colliders[0].size.x, Eps);
            Assert.AreEqual(FacilityModules.WallRunTag, spec.tag);
        }

        [Test]
        public void DoorOpeningIsClearAndShutterFillsIt()
        {
            var spec = FacilityModules.Get(FacilityModuleKind.Doorframe);
            var opening = FacilityModules.Box(FacilityModules.DoorMinX + 0.01f, 0.01f, -0.2f,
                FacilityModules.DoorMaxX - 0.01f, FacilityModules.DoorHeight - 0.01f, 0.2f);
            foreach (var c in spec.colliders) Assert.IsFalse(c.Intersects(opening), c.ToString());
            float covered = 0f;
            for (int i = 0; i < FacilityModules.DoorSlatCount; i++)
            {
                var slat = FacilityModules.SlatCollider(i);
                slat.center += FacilityModules.SlatPosition(i);
                Assert.AreEqual(FacilityModules.DoorMinX, slat.min.x, Eps);
                Assert.AreEqual(FacilityModules.DoorMaxX, slat.max.x, Eps);
                Assert.AreEqual(i * FacilityModules.SlatHeight, slat.min.y, Eps, "slats stack without gaps");
                covered += slat.size.y;
            }
            Assert.AreEqual(FacilityModules.DoorHeight, covered, Eps);
        }

        [Test]
        public void OpenSlatsRetractInsideTheHeader()
        {
            for (int i = 0; i < FacilityModules.DoorSlatCount; i++)
            {
                float bottom = FacilityModules.SlatPosition(i).y + FacilityModules.SlatTravel(i);
                Assert.AreEqual(FacilityModules.DoorHeight, bottom, Eps, "fully open slat clears the opening");
                Assert.LessOrEqual(bottom + FacilityModules.SlatHeight, FacilityModules.Height + Eps, "stays inside the wall");
                foreach (var part in FacilityModules.SlatParts(i))
                    Assert.Less(Mathf.Max(Mathf.Abs(part.box.min.z), Mathf.Abs(part.box.max.z)), 0.13f, "hidden behind the header panel");
            }
        }

        [Test]
        public void ShardsTileThePaneWithoutOverlap()
        {
            var pane = FacilityModules.GlassCollider;
            var shards = new System.Collections.Generic.List<Bounds>();
            for (int r = 0; r < FacilityModules.ShardRows; r++)
                for (int c = 0; c < FacilityModules.ShardColumns; c++)
                    shards.Add(FacilityModules.Shard(c, r));
            foreach (var shard in shards)
                Assert.IsTrue(pane.Contains(shard.min) && pane.Contains(shard.max), shard.ToString());
            for (int i = 0; i < shards.Count; i++)
                for (int j = i + 1; j < shards.Count; j++)
                    Assert.IsFalse(shards[i].Intersects(shards[j]), $"{i} vs {j}");
            AssertVector(FacilityModules.WindowCenter, new Vector3(2f, 2f, 0f));
        }

        [Test]
        public void MeshBuilderWindsEveryTriangleOutward()
        {
            var part = new FacilityPart(FacilityModules.Box(1, 2, 3, 3, 5, 4), FacilitySlot.Dark);
            var mesh = FacilityMeshBuilder.Build("test", new[] { part }, out var slots);
            try
            {
                Assert.AreEqual(24, mesh.vertexCount);
                CollectionAssert.AreEqual(new[] { FacilitySlot.Dark }, slots);
                var v = mesh.vertices; var n = mesh.normals; var t = mesh.GetTriangles(0);
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                    var faceNormal = Vector3.Cross(b - a, c - a).normalized;
                    Assert.Greater(Vector3.Dot(faceNormal, (a + b + c) / 3f - part.box.center), 0f);
                    Assert.Greater(Vector3.Dot(faceNormal, n[t[i]]), 0.99f);
                }
                AssertVector(part.box.min, mesh.bounds.min);
                AssertVector(part.box.max, mesh.bounds.max);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void MeshSlotsAreCompactedInSlotOrder()
        {
            var parts = new[]
            {
                new FacilityPart(FacilityModules.Box(0, 0, 0, 1, 1, 1), FacilitySlot.Cyan),
                new FacilityPart(FacilityModules.Box(1, 0, 0, 2, 1, 1), FacilitySlot.White),
            };
            var mesh = FacilityMeshBuilder.Build("slots", parts, out var slots);
            try
            {
                CollectionAssert.AreEqual(new[] { FacilitySlot.White, FacilitySlot.Cyan }, slots);
                Assert.AreEqual(2, mesh.subMeshCount);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void TestRoomCoversTheWholePerimeter()
        {
            var plan = FacilityLayout.PlanRoom(new FacilityRoomOptions());
            AssertVector(new Vector3(16, 4, 16), plan.size);
            Assert.AreEqual(16, plan.modules.Count(m => m.group == "Floor"));
            foreach (var edge in new[] { "Walls/South", "Walls/North", "Walls/West", "Walls/East" })
                Assert.AreEqual(4, plan.modules.Where(m => m.group == edge).Sum(m => FacilityModules.Get(m.kind).widthCells), edge);
            Assert.AreEqual(2, plan.modules.Count(m => m.group == "Walls/West" && m.kind == FacilityModuleKind.WallrunPanel));
            Assert.AreEqual(1, plan.modules.Count(m => m.group == "Walls/South" && m.kind == FacilityModuleKind.Doorframe));
            Assert.AreEqual(1, plan.modules.Count(m => m.group == "Walls/East" && m.kind == FacilityModuleKind.Doorframe));
            Assert.AreEqual(2, plan.modules.Count(m => m.kind == FacilityModuleKind.WallWindow));
            Assert.AreEqual(4, plan.lights.Count);
        }

        [Test]
        public void RoomHasNoDuplicatesAndKeepsTheWallrunEdgeClear()
        {
            var plan = FacilityLayout.PlanRoom(new FacilityRoomOptions());
            var duplicates = plan.modules.GroupBy(m => (m.kind, m.position, m.yaw)).Where(g => g.Count() > 1);
            Assert.IsEmpty(duplicates);
            Assert.IsFalse(plan.modules.Any(m => m.kind == FacilityModuleKind.Column &&
                Mathf.Abs(m.position.x) < Eps && m.position.z > Eps && m.position.z < 16f - Eps));
        }

        [Test]
        public void RoomModulesSitOnTheFourMetreGrid()
        {
            foreach (var m in FacilityLayout.PlanRoom(new FacilityRoomOptions()).modules)
            {
                Assert.AreEqual(0f, Mathf.Abs(m.position.x / 4f - Mathf.Round(m.position.x / 4f)), Eps, m.kind + " x");
                Assert.AreEqual(0f, Mathf.Abs(m.position.z / 4f - Mathf.Round(m.position.z / 4f)), Eps, m.kind + " z");
                Assert.IsTrue(Mathf.Approximately(m.yaw, 0f) || Mathf.Approximately(m.yaw, -90f), m.kind + " yaw");
            }
        }

        [Test]
        public void OddWallrunEdgeFallsBackToAPlainWall()
        {
            var plan = FacilityLayout.PlanRoom(new FacilityRoomOptions { cellsZ = 3 });
            var west = plan.modules.Where(m => m.group == "Walls/West").ToList();
            Assert.AreEqual(1, west.Count(m => m.kind == FacilityModuleKind.WallrunPanel));
            Assert.AreEqual(1, west.Count(m => m.kind == FacilityModuleKind.Wall));
        }

        [Test]
        public void CorridorRunsOnBothSidesAndEndsInADoor()
        {
            var plan = FacilityLayout.PlanCorridor(new FacilityCorridorOptions());
            Assert.AreEqual(4, plan.modules.Count(m => m.kind == FacilityModuleKind.Floor));
            Assert.AreEqual(4, plan.modules.Count(m => m.kind == FacilityModuleKind.WallrunPanel));
            var door = plan.modules.Single(m => m.kind == FacilityModuleKind.Doorframe);
            AssertVector(new Vector3(16, 0, 0), door.position);
            Assert.AreEqual(-90f, door.yaw, Eps);
            Assert.AreEqual(4, plan.modules.Count(m => m.kind == FacilityModuleKind.Column));
            Assert.AreEqual(2, FacilityLayout.PlanCorridor(new FacilityCorridorOptions { startColumns = false })
                .modules.Count(m => m.kind == FacilityModuleKind.Column));
        }

        private static void AssertVector(Vector3 expected, Vector3 actual, string message = null)
        {
            Assert.AreEqual(expected.x, actual.x, Eps, message);
            Assert.AreEqual(expected.y, actual.y, Eps, message);
            Assert.AreEqual(expected.z, actual.z, Eps, message);
        }
    }
}
